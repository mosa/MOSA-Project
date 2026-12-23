// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Compare64x32 : BaseIRTransform
{
	public static readonly Compare64x32 Instance = new();

	private Compare64x32() : base(IR.Compare64x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Compare32x32.Compare(transform, context, ARM64.Cmp64);
	}
}
