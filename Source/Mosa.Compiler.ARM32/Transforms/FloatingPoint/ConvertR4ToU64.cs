// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.FloatingPoint;

/// <summary>
/// ConvertR4ToI64
/// </summary>
public sealed class ConvertR4ToU64 : BaseTransform
{
	public static readonly ConvertR4ToU64 Instance = new();

	private ConvertR4ToU64() : base(IR.ConvertR4ToU64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.ARM32.Math.FloatingPoint", "R4ToU64");
	}
}
