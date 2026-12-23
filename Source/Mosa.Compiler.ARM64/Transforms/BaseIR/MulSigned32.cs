// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MulSigned32 : BaseIRTransform
{
	public static readonly MulSigned32 Instance = new();

	private MulSigned32() : base(IR.MulSigned32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Multiply.Transform(transform, context, false, false);
}
