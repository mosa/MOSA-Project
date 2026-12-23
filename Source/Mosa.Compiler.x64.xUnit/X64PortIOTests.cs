// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x64.Transforms.FixedRegisters;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64PortIOTests
{
	[Theory]
	[InlineData(0, new byte[] { 0xE4, 0xCF })]
	[InlineData(1, new byte[] { 0x66, 0xE5, 0xCF })]
	[InlineData(2, new byte[] { 0xE5, 0xCF })]
	public void ImmediatePortReadUsesWidthSpecificOpcode(int width, byte[] expected)
	{
		var instruction = new[] { X64.In8, X64.In16, X64.In32 }[width];
		var result = new PhysicalRegisters(false).Allocate32(CPURegister.RAX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, result, Operand.CreateConstant32(0xCF));
		Assert.Equal(expected, Emit(node));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void IntrinsicZeroExtendsTheActualPortWidth(int width)
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move32, result, Operand.CreateConstant32(0xCF));
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var name = new[] { "In8", "In16" }[width];
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, transform]);

		var portInstruction = new[] { X64.In8, X64.In16 }[width];
		var extension = new[] { X64.Movzx8To32, X64.Movzx16To32 }[width];
		Assert.Same(extension, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.True(context.Operand1.IsInt32);
		var port = context.Node.Previous;
		Assert.Same(portInstruction, port.Instruction);
		Assert.Same(context.Operand1, port.Result);
		Assert.True(port.Result.IsInt32);
	}

	[Fact]
	public void IntrinsicIn32WritesTheFull32BitResult()
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move32, result, Operand.CreateConstant32(0xCF));
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod("In32", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, transform]);

		Assert.Same(X64.In32, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.True(result.IsInt32);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void FixedRegisterLoweringUsesEaxAndPreservesResultWidth(int width)
	{
		var result = new VirtualRegisters(false).Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var portInstruction = new[] { X64.In8, X64.In16, X64.In32 }[width];
		context.SetInstruction(portInstruction, result, Operand.CreateConstant32(0xCF));
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, new PhysicalRegisters(false));
		BaseTransform rule = new BaseTransform[] { In8.Instance, In16.Instance, In32.Instance }[width];

		rule.Transform(context, transform);

		var extension = new[] { X64.Movzx8To32, X64.Movzx16To32, X64.Mov32 }[width];
		Assert.Same(extension, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.True(context.Operand1.IsPhysicalRegister);
		Assert.Equal(CPURegister.RAX, context.Operand1.Register);
		Assert.True(context.Operand1.IsInt32);
		var port = context.Node.Previous;
		Assert.Same(portInstruction, port.Instruction);
		Assert.Same(context.Operand1, port.Result);
		Assert.Equal(CPURegister.RDX, port.Operand1.Register);
		Assert.Same(X64.Mov32, port.Previous.Instruction);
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
