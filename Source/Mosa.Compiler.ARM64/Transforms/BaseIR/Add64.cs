// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Add64 : BaseIRTransform
{
	public static readonly Add64 Instance = new();

	private Add64() : base(IR.Add64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		if (StackAddress.TryTransform(transform, context))
			return;

		Framework.Transform.MoveConstantRight(context);
		Translate(transform, context, ARM64.Add64, true);
	}
}
