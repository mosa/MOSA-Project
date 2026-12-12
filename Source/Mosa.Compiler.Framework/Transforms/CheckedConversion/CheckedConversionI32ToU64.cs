// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionI32ToU64
/// </summary>
public sealed class CheckedConversionI32ToU64 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionI32ToU64 Instance = new();

	private CheckedConversionI32ToU64() : base(IR.CheckedConversionI32ToU64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "I4ToU8");
	}
}
