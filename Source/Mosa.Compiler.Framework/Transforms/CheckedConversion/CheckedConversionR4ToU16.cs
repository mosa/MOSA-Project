// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionR4ToU16
/// </summary>
public sealed class CheckedConversionR4ToU16 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionR4ToU16 Instance = new();

	private CheckedConversionR4ToU16() : base(IR.CheckedConversionR4ToU16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "R4ToU2");
	}
}
