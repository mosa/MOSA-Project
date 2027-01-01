// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.RuntimeCall;

public sealed class RemSigned64 : BaseTransform
{
	public static readonly RemSigned64 Instance = new();

	private RemSigned64() : base(IR.RemSigned64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.Math.Division", "smod64");
	}
}
