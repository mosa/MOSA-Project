// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class SignExtend32x64 : BaseIRTransform
{
	public static readonly SignExtend32x64 Instance = new();

	private SignExtend32x64() : base(IR.SignExtend32x64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Sxtw64, context.Result, operand);
	}
}
