// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// SignExtend8x64
/// </summary>
public sealed class SignExtend8x64 : BaseIRTransform
{
	public static readonly SignExtend8x64 Instance = new();

	private SignExtend8x64() : base(IR.SignExtend8x64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		ExtendInteger(context, transform, X64.Movsx8To64);
	}
}
