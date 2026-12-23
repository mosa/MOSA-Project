// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MulUnsigned64 : BaseIRTransform
{
	public static readonly MulUnsigned64 Instance = new();

	private MulUnsigned64() : base(IR.MulUnsigned64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Multiply.Transform(transform, context, true, true);
}
