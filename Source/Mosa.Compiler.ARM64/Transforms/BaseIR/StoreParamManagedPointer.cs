// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class StoreParamManagedPointer : BaseIRTransform
{
	public static readonly StoreParamManagedPointer Instance = new();

	private StoreParamManagedPointer() : base(IR.StoreParamManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformStore(transform, context, ARM64.Str64, transform.StackFrame, context.Operand1, context.Operand2);
	}
}
