// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionI64ToI8
/// </summary>
public sealed class CheckedConversionI64ToI8 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionI64ToI8 Instance = new();

	private CheckedConversionI64ToI8() : base(IR.CheckedConversionI64ToI8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "I8ToI1");
	}
}
