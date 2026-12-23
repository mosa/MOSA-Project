// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Move64 : BaseIRTransform
{
	public static readonly Move64 Instance = new();

	private Move64() : base(IR.Move64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var source = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Mov64, context.Result, source);
	}
}
