// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadManagedPointer : BaseIRTransform
{
	public static readonly LoadManagedPointer Instance = new();

	private LoadManagedPointer() : base(IR.LoadManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.OrderLoadStoreOperands(context);
		TransformLoad(transform, context, ARM64.Ldr64, context.Result, context.Operand1, context.Operand2);
	}
}
