// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadParamObject : BaseIRTransform
{
	public static readonly LoadParamObject Instance = new();

	private LoadParamObject() : base(IR.LoadParamObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, ARM64.Ldr64, context.Result, transform.StackFrame, context.Operand1);
	}
}
