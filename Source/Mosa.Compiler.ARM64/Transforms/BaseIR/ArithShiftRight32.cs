// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ArithShiftRight32 : BaseIRTransform
{
	public static readonly ArithShiftRight32 Instance = new();

	private ArithShiftRight32() : base(IR.ArithShiftRight32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => Shift.Transform(transform, context, ARM64.Asr32, ARM64.Asr64, false);
}
