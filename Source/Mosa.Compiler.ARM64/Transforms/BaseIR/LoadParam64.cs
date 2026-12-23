// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadParam64 : BaseIRTransform
{
	public static readonly LoadParam64 Instance = new();

	private LoadParam64() : base(IR.LoadParam64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, ARM64.Ldr64, context.Result, transform.StackFrame, context.Operand1);
	}
}
