// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MulUnsigned32 : BaseIRTransform
{
	public static readonly MulUnsigned32 Instance = new();

	private MulUnsigned32() : base(IR.MulUnsigned32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Multiply.Transform(transform, context, false, true);
}
