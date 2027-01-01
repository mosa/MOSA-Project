// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Compare32x32 : BaseIRTransform
{
	public static readonly Compare32x32 Instance = new();

	private Compare32x32() : base(IR.Compare32x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Compare(transform, context, ARM64.Cmp32);
	}

	internal static void Compare(Transform transform, Context context, BaseInstruction compare)
	{
		MoveConstantRightForComparison(context);
		var result = context.Result;
		var condition = context.ConditionCode;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegisterOrImmediate(transform, context, context.Operand2);

		context.SetInstruction(compare, null, operand1, operand2);
		context.AppendInstruction(ARM64.CSet32, condition, result);
	}
}
