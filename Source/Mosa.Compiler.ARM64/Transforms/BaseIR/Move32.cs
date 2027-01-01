// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Move32 : BaseIRTransform
{
	public static readonly Move32 Instance = new();

	private Move32() : base(IR.Move32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var source = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Mov32, context.Result, source);
	}
}
