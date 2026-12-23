// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadObject : BaseIRTransform
{
	public static readonly LoadObject Instance = new();

	private LoadObject() : base(IR.LoadObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.OrderLoadStoreOperands(context);
		TransformLoad(transform, context, ARM64.Ldr64, context.Result, context.Operand1, context.Operand2);
	}
}
