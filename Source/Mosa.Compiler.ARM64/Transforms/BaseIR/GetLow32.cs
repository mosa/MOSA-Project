// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class GetLow32 : BaseIRTransform
{
	public static readonly GetLow32 Instance = new();
	private GetLow32() : base(IR.GetLow32, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Mov32, context.Result, operand);
	}
}
