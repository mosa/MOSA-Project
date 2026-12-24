// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Rewrite;

public sealed class NegR4 : BaseTransform
{
	public static readonly NegR4 Instance = new();

	private NegR4() : base(IR.NegR4, TransformType.Auto | TransformType.Optimization, 100)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		context.SetInstruction(IR.SubR4, result, Operand.CreateConstantR4(-0f), operand);
	}
}
