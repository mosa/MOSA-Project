// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Branch32 : BaseIRTransform
{
	public static readonly Branch32 Instance = new();

	private Branch32() : base(IR.Branch32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Branch(transform, context, ARM64.Cmp32);
	}

	internal static void Branch(Transform transform, Context context, BaseInstruction compare)
	{
		MoveConstantRightForComparison(context);
		var target = context.BranchTarget1;
		var condition = context.ConditionCode;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegisterOrImmediate(transform, context, context.Operand2);

		context.SetInstruction(compare, null, operand1, operand2);
		context.AppendInstruction(ARM64.BCond, condition, target);
	}
}
