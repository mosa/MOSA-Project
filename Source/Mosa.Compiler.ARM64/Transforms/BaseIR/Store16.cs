// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Store16 : BaseIRTransform
{
	public static readonly Store16 Instance = new();

	private Store16() : base(IR.Store16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformStore(transform, context, ARM64.Str16, context.Operand1, context.Operand2, context.Operand3);
	}
}
