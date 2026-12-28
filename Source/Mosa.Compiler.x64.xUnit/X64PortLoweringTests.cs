// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x64.Transforms.FixedRegisters;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public sealed class X64PortLoweringTests
{
	public static IEnumerable<object[]> PortCases()
	{
		foreach (var width in new[] { 8, 16, 32 })
			foreach (var port in new uint[] { 0, 255, 256, 65535 })
				foreach (var input in new[] { true, false })
					yield return [width, port, input];
	}

	[Theory]
	[MemberData(nameof(PortCases))]
	public void LowersAndEncodesImmediateAndDxPorts(int width, uint portNumber, bool input)
	{
		var physical = new PhysicalRegisters(false);
		var virtuals = new VirtualRegisters(false);
		var value = virtuals.Allocate32();
		var port = Operand.CreateConstant32(portNumber);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, physical);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var (instruction, lowering) = Select(width, input);
		if (input)
			context.SetInstruction(instruction, value, port);
		else
			context.SetInstruction(instruction, null, port, value);
		var first = context.Node;

		Assert.True(lowering.Match(context, transform));
		lowering.Transform(context, transform);

		var immediate = portNumber <= byte.MaxValue;
		var io = input ? (immediate ? first : first.Next) : (immediate ? first.Next : first.Next.Next);
		Assert.Same(instruction, io.Instruction);
		if (immediate)
			Assert.Same(port, io.Operand1);
		else
		{
			Assert.Equal(CPURegister.RDX, first.Result.Register);
			Assert.Same(port, first.Operand1);
			Assert.Equal(CPURegister.RDX, io.Operand1.Register);
		}

		Assert.Equal(CPURegister.RAX, input ? io.Result.Register : io.Operand2.Register);
		Assert.False(lowering.Match(new Context(io), transform));
		Assert.Equal(ExpectedEncoding(width, input, immediate, (byte)portNumber), Emit(io));
		if (input)
		{
			var move = width switch { 8 => X64.Movzx8To32, 16 => X64.Movzx16To32, _ => X64.Mov32 };
			Assert.Same(move, io.Next.Instruction);
			Assert.Same(value, io.Next.Result);
		}
		else
		{
			Assert.Same(X64.Mov64, io.Previous.Instruction);
			Assert.Same(value, io.Previous.Operand1);
			Assert.True(io.Next.IsBlockEndInstruction);
		}
	}

	[Theory]
	[InlineData(8)]
	[InlineData(16)]
	[InlineData(32)]
	public void VariablePortsContinueToUseDx(int width)
	{
		var registers = new VirtualRegisters(false);
		var port = registers.Allocate32();
		var value = registers.Allocate32();
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, new PhysicalRegisters(false));
		foreach (var input in new[] { true, false })
		{
			var (instruction, lowering) = Select(width, input);
			var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			if (input)
				context.SetInstruction(instruction, value, port);
			else
				context.SetInstruction(instruction, null, port, value);
			var first = context.Node;

			lowering.Transform(context, transform);

			Assert.Equal(CPURegister.RDX, first.Result.Register);
			Assert.Same(port, first.Operand1);
			Assert.Equal(ExpectedEncoding(width, input, false, 0), Emit(input ? first.Next : first.Next.Next));
		}
	}

	private static (BaseInstruction, BaseTransform) Select(int width, bool input) => (width, input) switch
	{
		(8, true) => (X64.In8, In8.Instance),
		(16, true) => (X64.In16, In16.Instance),
		(32, true) => (X64.In32, In32.Instance),
		(8, false) => (X64.Out8, Out8.Instance),
		(16, false) => (X64.Out16, Out16.Instance),
		(32, false) => (X64.Out32, Out32.Instance),
		_ => throw new ArgumentOutOfRangeException(nameof(width)),
	};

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
