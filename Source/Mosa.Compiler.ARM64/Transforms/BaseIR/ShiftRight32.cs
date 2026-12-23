// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ShiftRight32 : BaseIRTransform
{
	public static readonly ShiftRight32 Instance = new();

	private ShiftRight32() : base(IR.ShiftRight32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Shift.Transform(transform, context, ARM64.Lsr32, ARM64.Lsr64, true);
}
