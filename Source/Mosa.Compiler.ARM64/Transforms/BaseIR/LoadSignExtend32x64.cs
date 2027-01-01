// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadSignExtend32x64 : BaseIRTransform
{
	public static readonly LoadSignExtend32x64 Instance = new();

	private LoadSignExtend32x64() : base(IR.LoadSignExtend32x64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.OrderLoadStoreOperands(context);
		TransformLoad(transform, context, ARM64.Ldrsw64, context.Result, context.Operand1, context.Operand2);
	}
}
