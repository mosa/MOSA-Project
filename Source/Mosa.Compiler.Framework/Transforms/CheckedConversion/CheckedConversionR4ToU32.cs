// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionR4ToU32
/// </summary>
public sealed class CheckedConversionR4ToU32 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionR4ToU32 Instance = new();

	private CheckedConversionR4ToU32() : base(IR.CheckedConversionR4ToU32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "R4ToU4");
	}
}
