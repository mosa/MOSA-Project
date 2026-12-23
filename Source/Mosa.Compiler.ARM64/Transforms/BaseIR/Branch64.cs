// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Branch64 : BaseIRTransform
{
	public static readonly Branch64 Instance = new();

	private Branch64() : base(IR.Branch64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Branch32.Branch(transform, context, ARM64.Cmp64);
	}
}
