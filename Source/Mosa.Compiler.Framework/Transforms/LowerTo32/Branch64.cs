// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.LowerTo32;

public sealed class Branch64 : BaseLowerTo32Transform
{
	public static readonly Branch64 Instance = new();

	private readonly Branch64Extends branch64Extends = Branch64Extends.Instance; // BUG?

	private Branch64() : base(IR.Branch64, TransformType.Manual | TransformType.Optimization)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (context.Block.NextBlocks.Count == 1)
			return false;

		if (branch64Extends.Match(context, transform))
			return false;

		return base.Match(context, transform);
	}

	public override void Transform(Context context, Transform transform)
	{
		var target = context.BranchTarget1;

		if (TryGetHighWordComparison(context, out var value, out var condition))
		{
			var high = transform.VirtualRegisters.Allocate32();
			context.SetInstruction(IR.GetHigh32, high, value);
			context.AppendInstruction(IR.Branch32, condition, null, high, Operand.Constant32_0, target);
			return;
		}

		var operand1 = context.Operand1;
		var operand2 = context.Operand2;
		var branch = context.ConditionCode;
		var branchUnsigned = context.ConditionCode.GetUnsigned();

		var nextBlock = transform.Split(context);
		var newBlocks = transform.CreateNewBlockContexts(4, context.Label);

		// no branch
		Framework.Transform.UpdatePhiTargets(nextBlock.Block.NextBlocks, context.Block, nextBlock.Block);

		// Branch
		Framework.Transform.UpdatePhiTarget(target, context.Block, newBlocks[3].Block);

		var op0Low = transform.VirtualRegisters.Allocate32();
		var op0High = transform.VirtualRegisters.Allocate32();
		var op1Low = transform.VirtualRegisters.Allocate32();
		var op1High = transform.VirtualRegisters.Allocate32();

		context.SetInstruction(IR.GetLow32, op0Low, operand1);
		context.AppendInstruction(IR.GetHigh32, op0High, operand1);
		context.AppendInstruction(IR.GetLow32, op1Low, operand2);
		context.AppendInstruction(IR.GetHigh32, op1High, operand2);

		// Compare high (equal)
		context.AppendInstruction(IR.Branch32, ConditionCode.Equal, null, op0High, op1High, newBlocks[1].Block);
		context.AppendInstruction(IR.Jmp, newBlocks[0].Block);

		// Compare high
		newBlocks[0].AppendInstruction(IR.Branch32, branch, null, op0High, op1High, newBlocks[3].Block);
		newBlocks[0].AppendInstruction(IR.Jmp, newBlocks[2].Block);

		// Compare low
		newBlocks[1].AppendInstruction(IR.Branch32, branchUnsigned, null, op0Low, op1Low, newBlocks[3].Block);
		newBlocks[1].AppendInstruction(IR.Jmp, newBlocks[2].Block);

		// No branch
		newBlocks[2].AppendInstruction(IR.Jmp, nextBlock.Block);

		// Branch
		newBlocks[3].AppendInstruction(IR.Jmp, target);
	}
}
