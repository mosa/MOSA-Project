// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Store64 : BaseIRTransform
{
	public static readonly Store64 Instance = new();

	private Store64() : base(IR.Store64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformStore(transform, context, ARM64.Str64, context.Operand1, context.Operand2, context.Operand3);
	}
}
