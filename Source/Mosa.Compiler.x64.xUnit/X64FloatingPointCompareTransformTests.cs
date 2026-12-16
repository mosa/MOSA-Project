// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64FloatingPointCompareTransformTests
{
	[Theory]
	[InlineData(false, ConditionCode.GreaterOrEqual, false)]
	[InlineData(false, ConditionCode.UnsignedGreaterOrEqual, false)]
	[InlineData(false, ConditionCode.LessOrEqual, true)]
	[InlineData(false, ConditionCode.UnsignedLessOrEqual, true)]
	[InlineData(true, ConditionCode.GreaterOrEqual, false)]
	[InlineData(true, ConditionCode.UnsignedGreaterOrEqual, false)]
	[InlineData(true, ConditionCode.LessOrEqual, true)]
	[InlineData(true, ConditionCode.UnsignedLessOrEqual, true)]
	public void OrderedInclusiveComparisonUsesCorrectOperands(bool isDouble, ConditionCode condition, bool swapOperands)
	{
		var registers = new VirtualRegisters(false);
		var left = isDouble ? registers.AllocateR8() : registers.AllocateR4();
		var right = isDouble ? registers.AllocateR8() : registers.AllocateR4();
		var result = registers.Allocate32();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var context = new Context(node);
		context.SetInstruction(isDouble ? IR.CompareR8 : IR.CompareR4, condition, result, left, right);

		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		if (isDouble)
			CompareR8.Instance.Transform(context, transform);
		else
			CompareR4.Instance.Transform(context, transform);

		Assert.Same(isDouble ? X64.Ucomisd : X64.Ucomiss, node.Instruction);
		Assert.Same(swapOperands ? right : left, node.Operand1);
		Assert.Same(swapOperands ? left : right, node.Operand2);
		Assert.Same(X64.Setcc, node.Next.Instruction);
		Assert.Equal(ConditionCode.NoCarry, node.Next.ConditionCode);
		Assert.Same(X64.Movzx8To32, node.Next.Next.Instruction);
		Assert.Same(result, node.Next.Next.Result);
		Assert.Same(node.Next.Result, node.Next.Next.Operand1);
	}

	[Theory]
	[InlineData(false, ConditionCode.Equal, ConditionCode.NoParity)]
	[InlineData(false, ConditionCode.NotEqual, ConditionCode.Parity)]
	[InlineData(true, ConditionCode.Equal, ConditionCode.NoParity)]
	[InlineData(true, ConditionCode.NotEqual, ConditionCode.Parity)]
	public void EqualityCombinesComparisonAndUnorderedFlags(bool isDouble, ConditionCode condition, ConditionCode parityCondition)
	{
		var registers = new VirtualRegisters(false);
		var left = isDouble ? registers.AllocateR8() : registers.AllocateR4();
		var right = isDouble ? registers.AllocateR8() : registers.AllocateR4();
		var result = registers.Allocate32();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var context = new Context(node);
		context.SetInstruction(isDouble ? IR.CompareR8 : IR.CompareR4, condition, result, left, right);

		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		if (isDouble)
			CompareR8.Instance.Transform(context, transform);
		else
			CompareR4.Instance.Transform(context, transform);

		Assert.Same(isDouble ? X64.Ucomisd : X64.Ucomiss, node.Instruction);
		Assert.Same(left, node.Operand1);
		Assert.Same(right, node.Operand2);
		var comparison = node.Next;
		var parity = comparison.Next;
		var extendComparison = parity.Next;
		var extendParity = extendComparison.Next;
		var combine = extendParity.Next;
		Assert.Same(X64.Setcc, comparison.Instruction);
		Assert.Equal(condition, comparison.ConditionCode);
		Assert.Same(X64.Setcc, parity.Instruction);
		Assert.Equal(parityCondition, parity.ConditionCode);
		Assert.Same(X64.Movzx8To32, extendComparison.Instruction);
		Assert.Same(comparison.Result, extendComparison.Operand1);
		Assert.Same(X64.Movzx8To32, extendParity.Instruction);
		Assert.Same(parity.Result, extendParity.Operand1);
		Assert.Same(condition == ConditionCode.Equal ? X64.And32 : X64.Or32, combine.Instruction);
		Assert.Same(result, combine.Result);
		Assert.Same(extendComparison.Result, combine.Operand1);
		Assert.Same(extendParity.Result, combine.Operand2);
	}
}
