// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Rewrite;

public sealed class NegR8 : BaseTransform
{
	public static readonly NegR8 Instance = new();

	private NegR8() : base(IR.NegR8, TransformType.Auto | TransformType.Optimization, 100)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		context.SetInstruction(IR.SubR8, result, Operand.CreateConstantR8(-0d), operand);
	}
}
