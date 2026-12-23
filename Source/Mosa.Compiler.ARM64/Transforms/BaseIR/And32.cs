// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class And32 : BaseIRTransform
{
	public static readonly And32 Instance = new();

	private And32() : base(IR.And32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Framework.Transform.MoveConstantRight(context);
		Translate(transform, context, ARM64.And32, true);
	}
}
