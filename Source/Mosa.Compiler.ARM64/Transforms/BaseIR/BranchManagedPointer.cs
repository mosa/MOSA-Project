// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class BranchManagedPointer : BaseIRTransform
{
	public static readonly BranchManagedPointer Instance = new();

	private BranchManagedPointer() : base(IR.BranchManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Branch32.Branch(transform, context, ARM64.Cmp64);
	}
}
