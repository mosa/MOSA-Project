// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Xor32 : BaseIRTransform
{
	public static readonly Xor32 Instance = new();

	private Xor32() : base(IR.Xor32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Framework.Transform.MoveConstantRight(context);
		Translate(transform, context, ARM64.Eor32, true);
	}
}
