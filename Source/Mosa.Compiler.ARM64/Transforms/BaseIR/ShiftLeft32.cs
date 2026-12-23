// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ShiftLeft32 : BaseIRTransform
{
	public static readonly ShiftLeft32 Instance = new();

	private ShiftLeft32() : base(IR.ShiftLeft32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Shift.Transform(transform, context, ARM64.Lsl32, ARM64.Lsl64, false);
}
