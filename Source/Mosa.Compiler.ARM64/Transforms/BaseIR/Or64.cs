// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Or64 : BaseIRTransform
{
	public static readonly Or64 Instance = new();

	private Or64() : base(IR.Or64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Framework.Transform.MoveConstantRight(context);
		Translate(transform, context, ARM64.Orr64, true);
	}
}
