// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.FloatingPoint;

/// <summary>
/// ConvertR8ToI64
/// </summary>
public sealed class ConvertR8ToU64 : BaseTransform
{
	public static readonly ConvertR8ToU64 Instance = new();

	private ConvertR8ToU64() : base(IR.ConvertR8ToU64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.ARM32.Math.FloatingPoint", "R8ToU64");
	}
}
