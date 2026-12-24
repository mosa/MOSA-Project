// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Neg32 : BaseIRTransform
{
	public static readonly Neg32 Instance = new();

	private Neg32() : base(IR.Neg32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		context.SetInstruction(IR.Sub32, result, Operand.Constant32_0, operand);
		Translate(transform, context, ARM64.Sub32, false);
	}
}

public sealed class Neg64 : BaseIRTransform
{
	public static readonly Neg64 Instance = new();

	private Neg64() : base(IR.Neg64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		context.SetInstruction(IR.Sub64, result, Operand.Constant64_0, operand);
		Translate(transform, context, ARM64.Sub64, false);
	}
}
