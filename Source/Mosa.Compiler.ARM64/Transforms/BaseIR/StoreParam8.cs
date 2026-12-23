// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class StoreParam8 : BaseIRTransform
{
	public static readonly StoreParam8 Instance = new();

	private StoreParam8() : base(IR.StoreParam8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformStore(transform, context, ARM64.Str8, transform.StackFrame, context.Operand1, context.Operand2);
	}
}
