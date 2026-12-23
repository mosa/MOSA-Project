// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadParamSignExtend8x32 : BaseIRTransform
{
	public static readonly LoadParamSignExtend8x32 Instance = new();

	private LoadParamSignExtend8x32() : base(IR.LoadParamSignExtend8x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, ARM64.Ldrsb32, context.Result, transform.StackFrame, context.Operand1);
	}
}
