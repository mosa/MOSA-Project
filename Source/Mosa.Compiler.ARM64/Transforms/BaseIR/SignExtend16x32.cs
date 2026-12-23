// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class SignExtend16x32 : BaseIRTransform
{
	public static readonly SignExtend16x32 Instance = new();

	private SignExtend16x32() : base(IR.SignExtend16x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Sxth32, context.Result, operand);
	}
}
