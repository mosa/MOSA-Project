// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadParam32 : BaseIRTransform
{
	public static readonly LoadParam32 Instance = new();

	private LoadParam32() : base(IR.LoadParam32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, ARM64.Ldr32, context.Result, transform.StackFrame, context.Operand1);
	}
}
