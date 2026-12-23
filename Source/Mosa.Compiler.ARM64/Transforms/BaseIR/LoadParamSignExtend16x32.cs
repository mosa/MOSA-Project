// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadParamSignExtend16x32 : BaseIRTransform
{
	public static readonly LoadParamSignExtend16x32 Instance = new();

	private LoadParamSignExtend16x32() : base(IR.LoadParamSignExtend16x32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, ARM64.Ldrsh32, context.Result, transform.StackFrame, context.Operand1);
	}
}
