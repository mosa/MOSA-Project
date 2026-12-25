// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class IntegerExtensionTests
{
	[Fact]
	public void GetLow32RewritesToNative32BitMove()
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var input = registers.Allocate64();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(IR.GetLow32, result, input);

		GetLow32.Instance.Transform(new Context(node), new Transform());

		Assert.Same(X64.Mov32, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.Same(input, node.Operand1);
	}

	public static IEnumerable<object[]> Extensions =>
	[
		[SignExtend8x32.Instance, IR.SignExtend8x32, X64.Movsx8To32, false],
		[SignExtend8x64.Instance, IR.SignExtend8x64, X64.Movsx8To64, true],
		[SignExtend16x32.Instance, IR.SignExtend16x32, X64.Movsx16To32, false],
		[SignExtend16x64.Instance, IR.SignExtend16x64, X64.Movsx16To64, true],
		[SignExtend32x64.Instance, IR.SignExtend32x64, X64.Movsx32To64, true],
		[ZeroExtend8x32.Instance, IR.ZeroExtend8x32, X64.Movzx8To32, false],
		[ZeroExtend8x64.Instance, IR.ZeroExtend8x64, X64.Movzx8To64, true],
		[ZeroExtend16x32.Instance, IR.ZeroExtend16x32, X64.Movzx16To32, false],
		[ZeroExtend16x64.Instance, IR.ZeroExtend16x64, X64.Movzx16To64, true],
		[ZeroExtend32x64.Instance, IR.ZeroExtend32x64, X64.Movzx32To64, true]
	];

	[Theory]
	[MemberData(nameof(Extensions))]
	public void ConstantInputsAreMaterializedBeforeRegisterOnlyExtension(BaseIRTransform lowering, BaseInstruction ir, BaseInstruction instruction, bool result64)
	{
		var registers = new VirtualRegisters(false);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters), BindingFlags.Instance | BindingFlags.Public).SetValue(transform, registers);
		var block = new BasicBlocks().CreateBlock();
		var node = block.AfterFirst;
		var result = result64 ? registers.Allocate64() : registers.Allocate32();
		var value = Operand.CreateConstant(0xFFFFFF80u);
		node.SetInstruction(ir, result, value);

		lowering.Transform(new Context(node), transform);

		Assert.Same(instruction, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.True(node.Operand1.IsVirtualRegister);
		Assert.Same(X64.Mov32, node.Previous.Instruction);
		Assert.Same(node.Operand1, node.Previous.Result);
		Assert.Same(value, node.Previous.Operand1);
	}

	[Theory]
	[MemberData(nameof(Extensions))]
	public void RegisterInputsRemainUnchanged(BaseIRTransform lowering, BaseInstruction ir, BaseInstruction instruction, bool result64)
	{
		var registers = new VirtualRegisters(false);
		var block = new BasicBlocks().CreateBlock();
		var node = block.AfterFirst;
		var result = result64 ? registers.Allocate64() : registers.Allocate32();
		var input = registers.Allocate32();
		node.SetInstruction(ir, result, input);

		lowering.Transform(new Context(node), new Transform());

		Assert.Same(instruction, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.Same(input, node.Operand1);
		Assert.True(node.Previous.IsBlockStartInstruction);
	}
}
