// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.RuntimeCall;

public sealed class RemR4 : BaseTransform
{
	public static readonly RemR4 Instance = new();

	private RemR4() : base(IR.RemR4, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.Math.FloatingPointRemainder", "RemR4");
	}
}
