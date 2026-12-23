// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MulSigned64 : BaseIRTransform
{
	public static readonly MulSigned64 Instance = new();

	private MulSigned64() : base(IR.MulSigned64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Multiply.Transform(transform, context, true, false);
}
