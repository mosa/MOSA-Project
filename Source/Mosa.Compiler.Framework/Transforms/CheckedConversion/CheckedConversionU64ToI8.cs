// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionU64ToI8
/// </summary>
public sealed class CheckedConversionU64ToI8 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionU64ToI8 Instance = new();

	private CheckedConversionU64ToI8() : base(IR.CheckedConversionU64ToI8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "U8ToI1");
	}
}
