// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionU32ToI16
/// </summary>
public sealed class CheckedConversionU32ToI16 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionU32ToI16 Instance = new();

	private CheckedConversionU32ToI16() : base(IR.CheckedConversionU32ToI16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "U4ToI2");
	}
}
