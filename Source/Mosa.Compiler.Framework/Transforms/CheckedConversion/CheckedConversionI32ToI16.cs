// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionI32ToI16
/// </summary>
public sealed class ConvertU64ToR8 : BaseCheckedConversionTransform
{
	public static readonly ConvertU64ToR8 Instance = new();

	private ConvertU64ToR8() : base(IR.CheckedConversionI32ToI16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "I4ToI2");
	}
}
