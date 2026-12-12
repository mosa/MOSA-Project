// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.CheckedConversion;

/// <summary>
/// CheckedConversionR8ToU32
/// </summary>
public sealed class CheckedConversionR8ToU32 : BaseCheckedConversionTransform
{
	public static readonly CheckedConversionR8ToU32 Instance = new();

	private CheckedConversionR8ToU32() : base(IR.CheckedConversionR8ToU32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallCheckedConversion(transform, context, "R8ToU4");
	}
}
