// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ShiftRight64 : BaseIRTransform
{
	public static readonly ShiftRight64 Instance = new();

	private ShiftRight64() : base(IR.ShiftRight64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => TransformShift(context, transform, ARM64.Lsr32, ARM64.Lsr64, true);
}
