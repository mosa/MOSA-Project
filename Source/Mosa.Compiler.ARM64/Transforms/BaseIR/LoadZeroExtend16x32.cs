// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadZeroExtend16x32 : BaseIRTransform
{
	public static readonly LoadZeroExtend16x32 Instance = new();

	private LoadZeroExtend16x32() : base(IR.LoadZeroExtend16x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.OrderLoadStoreOperands(context);
		TransformLoad(transform, context, ARM64.Ldr16, context.Result, context.Operand1, context.Operand2);
	}
}
