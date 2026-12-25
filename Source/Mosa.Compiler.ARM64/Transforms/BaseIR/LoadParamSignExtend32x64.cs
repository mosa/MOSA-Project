// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class LoadParamSignExtend32x64 : BaseIRTransform
{
	public static readonly LoadParamSignExtend32x64 Instance = new();
	private LoadParamSignExtend32x64() : base(IR.LoadParamSignExtend32x64, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, ARM64.Ldrsw64, context.Result, transform.StackFrame, context.Operand1);
	}
}
