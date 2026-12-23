// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MoveObject : BaseIRTransform
{
	public static readonly MoveObject Instance = new();

	private MoveObject() : base(IR.MoveObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var source = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Mov64, context.Result, source);
	}
}
