// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class CompareManagedPointer : BaseIRTransform
{
	public static readonly CompareManagedPointer Instance = new();

	private CompareManagedPointer() : base(IR.CompareManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Compare32x32.Compare(transform, context, ARM64.Cmp64);
	}
}
