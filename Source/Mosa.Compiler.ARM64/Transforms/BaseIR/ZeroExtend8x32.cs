// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ZeroExtend8x32 : BaseIRTransform
{
	public static readonly ZeroExtend8x32 Instance = new();

	private ZeroExtend8x32() : base(IR.ZeroExtend8x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Uxtb32, context.Result, operand);
	}
}
