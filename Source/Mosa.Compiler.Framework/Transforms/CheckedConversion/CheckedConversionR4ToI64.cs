// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionR4ToI64
/// </summary>
public sealed class CheckedConversionR4ToI64 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionR4ToI64 Instance = new();

	private CheckedConversionR4ToI64() : base(IR.CheckedConversionR4ToI64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "R4ToI8");
	}
}
