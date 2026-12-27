// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MoveManagedPointer : BaseIRTransform
{
	public static readonly MoveManagedPointer Instance = new();

	private MoveManagedPointer() : base(IR.MoveManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		BaseIR.Move64.Instance.Transform(context, transform);
	}
}
