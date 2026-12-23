// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ShiftLeft64 : BaseIRTransform
{
	public static readonly ShiftLeft64 Instance = new();

	private ShiftLeft64() : base(IR.ShiftLeft64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Shift.Transform(transform, context, ARM64.Lsl32, ARM64.Lsl64, false);
}
