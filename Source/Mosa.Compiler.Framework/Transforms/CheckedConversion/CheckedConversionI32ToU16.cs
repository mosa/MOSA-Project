// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionI32ToU16
/// </summary>
public sealed class CheckedConversionI32ToU16 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionI32ToU16 Instance = new();

	private CheckedConversionI32ToU16() : base(IR.CheckedConversionI32ToU16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "I4ToU2");
	}
}
