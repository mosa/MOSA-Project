// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Manual.Propagate;

public sealed class MoveObjectPropagateConstant : BaseTransform
{
	public static readonly MoveObjectPropagateConstant Instance = new();

	private MoveObjectPropagateConstant() : base(IR.MoveObject, TransformType.Manual | TransformType.Optimization, 40)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (!context.Result.IsDefinedOnce)
			return false;

		if (!context.Operand1.IsResolvedConstant)
			return false;

		foreach (var use in context.Result.Uses)
			if (use.Instruction.RequiresRegisterOperands)
				return false;

		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = context.Operand1;

		foreach (var use in result.Uses.ToArray())
			use.ReplaceOperand(result, operand1);

		context.SetNop();
	}
}
