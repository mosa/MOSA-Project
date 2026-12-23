// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// ZeroExtend16x64
/// </summary>
public sealed class ZeroExtend16x64 : BaseIRTransform
{
	public static readonly ZeroExtend16x64 Instance = new();

	private ZeroExtend16x64() : base(IR.ZeroExtend16x64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		ExtendInteger(context, transform, X64.Movzx16To64);
	}
}
