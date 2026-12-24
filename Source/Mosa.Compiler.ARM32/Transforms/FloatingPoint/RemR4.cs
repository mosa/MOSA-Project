// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.FloatingPoint;

/// <summary>
/// RemR4
/// </summary>
public sealed class RemR4 : BaseTransform
{
	public static readonly RemR4 Instance = new();

	private RemR4() : base(IR.RemR4, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.ARM32.Math.FloatingPointRemainder", "RemR4");
	}
}
