// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ArithShiftRight64 : BaseIRTransform
{
	public static readonly ArithShiftRight64 Instance = new();

	private ArithShiftRight64() : base(IR.ArithShiftRight64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform) => TransformShift(context, transform, ARM64.Asr32, ARM64.Asr64, false);
}
