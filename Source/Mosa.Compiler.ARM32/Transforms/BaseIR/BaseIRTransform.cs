// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

public abstract class BaseIRTransform : BaseARM32Transform
{
	public BaseIRTransform(BaseInstruction instruction, TransformType type, bool log = false)
		: base(instruction, type, log)
	{ }

	#region Overrides

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	#endregion Overrides

	#region Helpers

	protected static void TransformMultiply(Context context, Transform transform)
	{
		Framework.Transform.MoveConstantRight(context);
		Translate(transform, context, ARM32.Mul, false);
	}

	protected static void MaterializeCondition(Context context, Transform transform, ConditionCode condition, Operand result)
	{
		var nextBlock = transform.Split(context);
		var branches = transform.CreateNewBlockContexts(2, context.Label);

		context.AppendInstruction(ARM32.B, condition, branches[0].Block);
		context.AppendInstruction(ARM32.B, ConditionCode.Always, branches[1].Block);

		branches[0].AppendInstruction(ARM32.Mov, result, Operand.Constant32_1);
		branches[0].AppendInstruction(ARM32.B, ConditionCode.Always, nextBlock.Block);
		branches[1].AppendInstruction(ARM32.Mov, result, Operand.Constant32_0);
		branches[1].AppendInstruction(ARM32.B, ConditionCode.Always, nextBlock.Block);
	}

	protected static ConditionCode FloatingPointCondition(ConditionCode condition)
	{
		return condition switch
		{
			ConditionCode.Less => ConditionCode.Signed,
			ConditionCode.LessOrEqual => ConditionCode.UnsignedLessOrEqual,
			ConditionCode.UnsignedLess => ConditionCode.Less,
			ConditionCode.UnsignedLessOrEqual => ConditionCode.LessOrEqual,
			_ => condition
		};
	}

	#endregion Helpers
}
