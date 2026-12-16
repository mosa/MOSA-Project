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
