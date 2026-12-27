// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class SubManagedPointer : BaseIRTransform
{
	public static readonly SubManagedPointer Instance = new();

	private SubManagedPointer() : base(IR.SubManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		BaseIR.Sub64.Instance.Transform(context, transform);
	}
}
