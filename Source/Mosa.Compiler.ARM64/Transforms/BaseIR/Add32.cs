// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Add32 : BaseIRTransform
{
	public static readonly Add32 Instance = new();

	private Add32() : base(IR.Add32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		if (context.Result.IsInt64 && StackAddress.TryTransform(transform, context))
			return;

		Framework.Transform.MoveConstantRight(context);
		Translate(transform, context, ARM64.Add32, true);
	}
}
