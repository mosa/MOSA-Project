// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// MoveObject
/// </summary>
public sealed class MoveObject : BaseIRTransform
{
	public static readonly MoveObject Instance = new();

	private MoveObject() : base(IR.MoveObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Translate(transform, context, ARM32.Mov, true);
	}
}
