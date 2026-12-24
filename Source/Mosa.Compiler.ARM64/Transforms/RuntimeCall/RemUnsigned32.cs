// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.RuntimeCall;

public sealed class RemUnsigned32 : BaseTransform
{
	public static readonly RemUnsigned32 Instance = new();

	private RemUnsigned32() : base(IR.RemUnsigned32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform)
	{
		transform.ReplaceWithCall(context, "Mosa.Runtime.Math.Division", "umod32");
	}
}
