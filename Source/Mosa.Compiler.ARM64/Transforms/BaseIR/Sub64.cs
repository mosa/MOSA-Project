// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Sub64 : BaseIRTransform
{
	public static readonly Sub64 Instance = new();

	private Sub64() : base(IR.Sub64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Translate(transform, context, ARM64.Sub64, true);
	}
}
