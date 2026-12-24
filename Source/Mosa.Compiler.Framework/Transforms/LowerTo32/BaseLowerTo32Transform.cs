// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.LowerTo32
{
	public abstract class BaseLowerTo32Transform : BaseTransform
	{
		public BaseLowerTo32Transform(BaseInstruction instruction, TransformType type, bool log = false)
			: base(instruction, type, log)
		{ }

		//public override int Priority => 0;

		public override bool Match(Context context, Transform transform)
		{
			return transform.Is32BitPlatform && transform.IsLowerTo32;
		}

		protected static bool TryGetHighWordComparison(Context context, out Operand value, out ConditionCode condition)
		{
			value = null;
			condition = ConditionCode.Undefined;

			if (context.Operand2.IsConstantZero && context.ConditionCode is ConditionCode.Less or ConditionCode.GreaterOrEqual)
			{
				value = context.Operand1;
				condition = context.ConditionCode;
				return true;
			}

			if (!context.Operand1.IsConstantZero)
				return false;

			if (context.ConditionCode == ConditionCode.Greater)
				condition = ConditionCode.Less;
			else if (context.ConditionCode == ConditionCode.LessOrEqual)
				condition = ConditionCode.GreaterOrEqual;
			else
				return false;

			value = context.Operand2;
			return true;
		}
	}
}
