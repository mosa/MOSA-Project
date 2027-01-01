// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class BranchObject : BaseIRTransform
{
	public static readonly BranchObject Instance = new();

	private BranchObject() : base(IR.BranchObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Branch32.Branch(transform, context, ARM64.Cmp64);
	}
}
