// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionR8ToI16
/// </summary>
public sealed class CheckedConversionR8ToI16 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionR8ToI16 Instance = new();

	private CheckedConversionR8ToI16() : base(IR.CheckedConversionR8ToI16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "R8ToI2");
	}
}
