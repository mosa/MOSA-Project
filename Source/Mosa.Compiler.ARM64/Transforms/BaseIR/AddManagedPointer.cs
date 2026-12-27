// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class AddManagedPointer : BaseIRTransform
{
	public static readonly AddManagedPointer Instance = new();

	private AddManagedPointer() : base(IR.AddManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		BaseIR.Add64.Instance.Transform(context, transform);
	}
}
