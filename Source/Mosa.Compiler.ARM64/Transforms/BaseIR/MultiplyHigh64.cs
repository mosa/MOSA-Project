// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MulHu64 : BaseIRTransform
{
	public static readonly MulHu64 Instance = new();

	private MulHu64() : base(IR.MulHu64, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var left = MaterializeMultiplyOperand(transform, context, context.Operand1, true, true);
		var right = MaterializeMultiplyOperand(transform, context, context.Operand2, true, true);
		context.SetInstruction(ARM64.Umulh, context.Result, left, right);
	}
}

public sealed class MulHs64 : BaseIRTransform
{
	public static readonly MulHs64 Instance = new();

	private MulHs64() : base(IR.MulHs64, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var left = MaterializeMultiplyOperand(transform, context, context.Operand1, true, false);
		var right = MaterializeMultiplyOperand(transform, context, context.Operand2, true, false);
		context.SetInstruction(ARM64.Smulh, context.Result, left, right);
	}
}
