// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x86.Transforms.FixedRegisters;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public sealed class X86PortLoweringTests
{
	[Theory]
	[InlineData(8, 0u)]
	[InlineData(8, 255u)]
	[InlineData(8, 256u)]
	[InlineData(8, 65535u)]
	[InlineData(16, 0u)]
	[InlineData(16, 255u)]
	[InlineData(16, 256u)]
	[InlineData(16, 65535u)]
	[InlineData(32, 0u)]
	[InlineData(32, 255u)]
	[InlineData(32, 256u)]
	[InlineData(32, 65535u)]
	public void InputLowersAndEncodesPortWithoutTruncation(int width, uint portNumber)
	{
		var (instruction, lowering) = Input(width);
		var physical = new PhysicalRegisters(true);
		var virtuals = new VirtualRegisters(true);
		var result = virtuals.Allocate32();
		var port = Operand.CreateConstant32(portNumber);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var transform = CreateTransform(physical);
		context.SetInstruction(instruction, result, port);
		var first = context.Node;

		Assert.True(lowering.Match(context, transform));
		lowering.Transform(context, transform);

		var immediate = portNumber <= byte.MaxValue;
		var io = immediate ? first : first.Next;
		Assert.Same(instruction, io.Instruction);
		Assert.Equal(CPURegister.EAX, io.Result.Register);
		if (immediate)
			Assert.Same(port, io.Operand1);
		else
		{
			Assert.Same(X86.Mov32, first.Instruction);
			Assert.Equal(CPURegister.EDX, first.Result.Register);
			Assert.Same(port, first.Operand1);
			Assert.Equal(CPURegister.EDX, io.Operand1.Register);
		}

		Assert.False(lowering.Match(new Context(io), transform));
		Assert.Equal(ExpectedEncoding(width, true, immediate, (byte)portNumber), Emit(io));
		Assert.Same(X86.Mov32, io.Next.Instruction);
		Assert.Same(result, io.Next.Result);
	}

	[Theory]
	[InlineData(8, 0u)]
	[InlineData(8, 255u)]
	[InlineData(8, 256u)]
	[InlineData(8, 65535u)]
	[InlineData(16, 0u)]
	[InlineData(16, 255u)]
	[InlineData(16, 256u)]
	[InlineData(16, 65535u)]
	[InlineData(32, 0u)]
	[InlineData(32, 255u)]
	[InlineData(32, 256u)]
	[InlineData(32, 65535u)]
	public void OutputLowersAndEncodesPortWithoutTruncation(int width, uint portNumber)
	{
		var (instruction, lowering) = Output(width);
		var physical = new PhysicalRegisters(true);
		var value = new VirtualRegisters(true).Allocate32();
		var port = Operand.CreateConstant32(portNumber);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var transform = CreateTransform(physical);
		context.SetInstruction(instruction, null, port, value);
		var first = context.Node;

		Assert.True(lowering.Match(context, transform));
		lowering.Transform(context, transform);

		var immediate = portNumber <= byte.MaxValue;
		var valueMove = immediate ? first : first.Next;
		var io = valueMove.Next;
		Assert.Same(X86.Mov32, valueMove.Instruction);
		Assert.Equal(CPURegister.EAX, valueMove.Result.Register);
		Assert.Same(value, valueMove.Operand1);
		Assert.Same(instruction, io.Instruction);
		if (immediate)
			Assert.Same(port, io.Operand1);
		else
		{
			Assert.Same(X86.Mov32, first.Instruction);
			Assert.Equal(CPURegister.EDX, first.Result.Register);
			Assert.Same(port, first.Operand1);
			Assert.Equal(CPURegister.EDX, io.Operand1.Register);
		}

		Assert.Equal(CPURegister.EAX, io.Operand2.Register);
		Assert.False(lowering.Match(new Context(io), transform));
		Assert.Equal(ExpectedEncoding(width, false, immediate, (byte)portNumber), Emit(io));
		Assert.True(io.Next.IsBlockEndInstruction);
	}

	[Theory]
	[InlineData(8)]
	[InlineData(16)]
	[InlineData(32)]
	public void RegisterPortsContinueToUseDx(int width)
	{
		var physical = new PhysicalRegisters(true);
		var virtuals = new VirtualRegisters(true);
		var port = virtuals.Allocate32();
		var value = virtuals.Allocate32();
		var transform = CreateTransform(physical);
		var (input, inputLowering) = Input(width);
		var inputContext = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		inputContext.SetInstruction(input, value, port);
		var inputFirst = inputContext.Node;
		inputLowering.Transform(inputContext, transform);
		Assert.Equal(CPURegister.EDX, inputFirst.Result.Register);
		Assert.Same(port, inputFirst.Operand1);
		Assert.Equal(ExpectedEncoding(width, true, false, 0), Emit(inputFirst.Next));

		var (output, outputLowering) = Output(width);
		var outputContext = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		outputContext.SetInstruction(output, null, port, value);
		var outputFirst = outputContext.Node;
		outputLowering.Transform(outputContext, transform);
		Assert.Equal(CPURegister.EDX, outputFirst.Result.Register);
		Assert.Same(port, outputFirst.Operand1);
		Assert.Equal(ExpectedEncoding(width, false, false, 0), Emit(outputFirst.Next.Next));
	}

	private static (BaseInstruction, BaseTransform) Input(int width) => width switch
	{
		8 => (X86.In8, In8.Instance),
		16 => (X86.In16, In16.Instance),
		32 => (X86.In32, In32.Instance),
		_ => throw new ArgumentOutOfRangeException(nameof(width)),
	};

	private static (BaseInstruction, BaseTransform) Output(int width) => width switch
	{
		8 => (X86.Out8, Out8.Instance),
		16 => (X86.Out16, Out16.Instance),
		32 => (X86.Out32, Out32.Instance),
		_ => throw new ArgumentOutOfRangeException(nameof(width)),
	};

	private static Transform CreateTransform(PhysicalRegisters registers)
	{
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, registers);
		return transform;
	}

	private static byte[] ExpectedEncoding(int width, bool input, bool immediate, byte port)
	{
		var opcode = input ? (immediate ? 0xE4 : 0xEC) : (immediate ? 0xE6 : 0xEE);
		if (width != 8)
			opcode++;
		var bytes = new List<byte>();
		if (width == 16)
			bytes.Add(0x66);
		bytes.Add((byte)opcode);
		if (immediate)
			bytes.Add(port);
		return bytes.ToArray();
	}

	private static byte[] Emit(Node node)
	{
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		node.Instruction.Emit(node, encoder);
		return stream.ToArray();
	}
}
