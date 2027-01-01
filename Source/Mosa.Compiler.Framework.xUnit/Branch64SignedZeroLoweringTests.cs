// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.LowerTo32;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class Branch64SignedZeroLoweringTests
{
	[Theory]
	[InlineData(ConditionCode.Less, false, ConditionCode.Less)]
	[InlineData(ConditionCode.GreaterOrEqual, false, ConditionCode.GreaterOrEqual)]
	[InlineData(ConditionCode.Greater, true, ConditionCode.Less)]
	[InlineData(ConditionCode.LessOrEqual, true, ConditionCode.GreaterOrEqual)]
	public void SignedComparisonAgainstZeroBranchesOnOnlyTheHighWord(ConditionCode condition, bool zeroOnLeft, ConditionCode expectedCondition)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var fallthrough = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate64();
		var operand1 = zeroOnLeft ? Operand.Constant64_0 : value;
		var operand2 = zeroOnLeft ? value : Operand.Constant64_0;
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Branch64, condition, null, operand1, operand2, target);
		block.NextBlocks.Add(fallthrough);
		fallthrough.PreviousBlocks.Add(block);
		var transform = CreateTransform(blocks, registers);

		Assert.True(Branch64.Instance.Match(context, transform));
		Branch64.Instance.Transform(context, transform);

		Assert.Same(IR.GetHigh32, block.AfterFirst.Instruction);
		Assert.Same(value, block.AfterFirst.Operand1);
		var high = block.AfterFirst.Result;
		var branch = block.AfterFirst.Next;
		Assert.Same(IR.Branch32, branch.Instruction);
		Assert.Equal(expectedCondition, branch.ConditionCode);
		Assert.Same(high, branch.Operand1);
		Assert.Same(Operand.Constant32_0, branch.Operand2);
		Assert.Same(target, branch.BranchTarget1);
		Assert.True(branch.Next.IsBlockEndInstruction);
	}

	[Theory]
	[InlineData(ConditionCode.Greater, false)]
	[InlineData(ConditionCode.LessOrEqual, false)]
	[InlineData(ConditionCode.Less, true)]
	[InlineData(ConditionCode.GreaterOrEqual, true)]
	public void OtherSignedComparisonsAgainstZeroKeepFullWidthLowering(ConditionCode condition, bool zeroOnLeft)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate64();
		var operand1 = zeroOnLeft ? Operand.Constant64_0 : value;
		var operand2 = zeroOnLeft ? value : Operand.Constant64_0;
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Branch64, condition, null, operand1, operand2, target);
		var transform = CreateTransform(blocks, registers);

		Branch64.Instance.Transform(context, transform);

		Assert.Same(IR.GetLow32, block.AfterFirst.Instruction);
	}

	[Theory]
	[InlineData(false, ConditionCode.Less, false, ConditionCode.Less)]
	[InlineData(false, ConditionCode.GreaterOrEqual, false, ConditionCode.GreaterOrEqual)]
	[InlineData(false, ConditionCode.Greater, true, ConditionCode.Less)]
	[InlineData(false, ConditionCode.LessOrEqual, true, ConditionCode.GreaterOrEqual)]
	[InlineData(true, ConditionCode.Less, false, ConditionCode.Less)]
	[InlineData(true, ConditionCode.GreaterOrEqual, false, ConditionCode.GreaterOrEqual)]
	[InlineData(true, ConditionCode.Greater, true, ConditionCode.Less)]
	[InlineData(true, ConditionCode.LessOrEqual, true, ConditionCode.GreaterOrEqual)]
	public void SignedComparisonValuesAgainstZeroUseOneHighWordCompare(bool isSSA, ConditionCode condition, bool zeroOnLeft, ConditionCode expectedCondition)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate64();
		var result = registers.Allocate64();
		var operand1 = zeroOnLeft ? Operand.Constant64_0 : value;
		var operand2 = zeroOnLeft ? value : Operand.Constant64_0;
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Compare64x64, condition, result, operand1, operand2);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		BaseTransform lowering = isSSA ? Compare64x64RestInSSA.Instance : Compare64x64Rest.Instance;

		lowering.Transform(context, transform);

		Assert.Same(IR.GetHigh32, block.AfterFirst.Instruction);
		Assert.Same(value, block.AfterFirst.Operand1);
		var high = block.AfterFirst.Result;
		var compare = block.AfterFirst.Next;
		Assert.Same(IR.Compare32x32, compare.Instruction);
		Assert.Equal(expectedCondition, compare.ConditionCode);
		Assert.Same(high, compare.Operand1);
		Assert.Same(Operand.Constant32_0, compare.Operand2);
		var extend = compare.Next;
		Assert.Same(IR.ZeroExtend32x64, extend.Instruction);
		Assert.Same(result, extend.Result);
		Assert.Same(compare.Result, extend.Operand1);
		Assert.True(extend.Next.IsBlockEndInstruction);
	}

	[Theory]
	[InlineData(false, ConditionCode.Less, false, ConditionCode.Less)]
	[InlineData(false, ConditionCode.GreaterOrEqual, false, ConditionCode.GreaterOrEqual)]
	[InlineData(false, ConditionCode.Greater, true, ConditionCode.Less)]
	[InlineData(false, ConditionCode.LessOrEqual, true, ConditionCode.GreaterOrEqual)]
	[InlineData(true, ConditionCode.Less, false, ConditionCode.Less)]
	[InlineData(true, ConditionCode.GreaterOrEqual, false, ConditionCode.GreaterOrEqual)]
	[InlineData(true, ConditionCode.Greater, true, ConditionCode.Less)]
	[InlineData(true, ConditionCode.LessOrEqual, true, ConditionCode.GreaterOrEqual)]
	public void SignedBooleanComparisonsAgainstZeroUseOneHighWordCompare(bool isSSA, ConditionCode condition, bool zeroOnLeft, ConditionCode expectedCondition)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate64();
		var result = registers.Allocate32();
		var operand1 = zeroOnLeft ? Operand.Constant64_0 : value;
		var operand2 = zeroOnLeft ? value : Operand.Constant64_0;
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Compare64x32, condition, result, operand1, operand2);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		BaseTransform lowering = isSSA ? Compare64x32RestInSSA.Instance : Compare64x32Rest.Instance;

		lowering.Transform(context, transform);

		Assert.Same(IR.GetHigh32, block.AfterFirst.Instruction);
		Assert.Same(value, block.AfterFirst.Operand1);
		var high = block.AfterFirst.Result;
		var compare = block.AfterFirst.Next;
		Assert.Same(IR.Compare32x32, compare.Instruction);
		Assert.Same(result, compare.Result);
		Assert.Equal(expectedCondition, compare.ConditionCode);
		Assert.Same(high, compare.Operand1);
		Assert.Same(Operand.Constant32_0, compare.Operand2);
		Assert.True(compare.Next.IsBlockEndInstruction);
	}

	private static Transform CreateTransform(BasicBlocks blocks, VirtualRegisters registers)
	{
		var transform = new Transform { BasicBlocks = blocks };
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		typeof(Transform).GetProperty(nameof(Transform.Is32BitPlatform)).SetValue(transform, true);
		typeof(Transform).GetProperty(nameof(Transform.Options)).SetValue(transform, TransformStageOption.LowerTo32);
		return transform;
	}
}
