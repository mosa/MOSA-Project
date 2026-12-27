// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Compare32x64 : BaseIRTransform
{
	public static readonly Compare32x64 Instance = new();

	private Compare32x64() : base(IR.Compare32x64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Compare32x32.Compare(transform, context, ARM64.Cmp32);
	}
}
