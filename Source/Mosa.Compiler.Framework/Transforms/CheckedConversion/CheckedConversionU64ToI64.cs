// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionU64ToI64
/// </summary>
public sealed class CheckedConversionU64ToI64 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionU64ToI64 Instance = new();

	private CheckedConversionU64ToI64() : base(IR.CheckedConversionU64ToI64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "U8ToI8");
	}
}
