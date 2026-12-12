// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionR4ToI8
/// </summary>
public sealed class CheckedConversionR4ToI8 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionR4ToI8 Instance = new();

	private CheckedConversionR4ToI8() : base(IR.CheckedConversionR4ToI8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "R4ToI1");
	}
}
