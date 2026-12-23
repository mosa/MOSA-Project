// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Or32 : BaseIRTransform
{
	public static readonly Or32 Instance = new();

	private Or32() : base(IR.Or32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Framework.Transform.MoveConstantRight(context);
		Translate(transform, context, ARM64.Orr32, true);
	}
}
