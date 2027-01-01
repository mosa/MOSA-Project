// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MoveObject : BaseIRTransform
{
	public static readonly MoveObject Instance = new();

	private MoveObject() : base(IR.MoveObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		BaseIR.Move64.Instance.Transform(context, transform);
	}
}
