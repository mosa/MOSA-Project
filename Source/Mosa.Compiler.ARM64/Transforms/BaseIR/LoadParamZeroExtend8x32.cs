// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadParamZeroExtend8x32 : BaseIRTransform
{
	public static readonly LoadParamZeroExtend8x32 Instance = new();

	private LoadParamZeroExtend8x32() : base(IR.LoadParamZeroExtend8x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, ARM64.Ldr8, context.Result, transform.StackFrame, context.Operand1);
	}
}
