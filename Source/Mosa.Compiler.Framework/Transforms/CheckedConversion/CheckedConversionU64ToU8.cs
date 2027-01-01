// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionU64ToU8
/// </summary>
public sealed class CheckedConversionU64ToU8 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionU64ToU8 Instance = new();

	private CheckedConversionU64ToU8() : base(IR.CheckedConversionU64ToU8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "U8ToI1");
	}
}
