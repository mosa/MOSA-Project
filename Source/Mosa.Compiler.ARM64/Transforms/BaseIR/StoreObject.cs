// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class StoreObject : BaseIRTransform
{
	public static readonly StoreObject Instance = new();

	private StoreObject() : base(IR.StoreObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformStore(transform, context, ARM64.Str64, context.Operand1, context.Operand2, context.Operand3);
	}
}
