// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.RuntimeCall;

/// <summary>
/// ConvertR4ToI32
/// </summary>
public sealed class ConvertR4ToI32 : BaseTransform
{
	public static readonly ConvertR4ToI32 Instance = new();

	private ConvertR4ToI32() : base(IR.ConvertR4ToI32, TransformType.Manual | TransformType.Transform, -100)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.Math.Conversion", "R4ToI4");
	}
}
