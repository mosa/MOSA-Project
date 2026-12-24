// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.FloatingPoint;

/// <summary>
/// RemR8
/// </summary>
public sealed class RemR8 : BaseTransform
{
	public static readonly RemR8 Instance = new();

	private RemR8() : base(IR.RemR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.ARM32.Math.FloatingPointRemainder", "RemR8");
	}
}
