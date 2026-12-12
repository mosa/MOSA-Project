// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.Conversion;

/// <summary>
/// ConvertU64ToR8
/// </summary>
public sealed class ConvertU64ToR8 : BaseConversionTransform
{
	public static readonly ConvertU64ToR8 Instance = new();

	private ConvertU64ToR8() : base(IR.ConvertU64ToR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		CallConversion(transform, context, "U64ToR8");
	}
}
