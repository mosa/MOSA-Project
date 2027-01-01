// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// ConvertI32ToR8
/// </summary>
public sealed class ConvertI32ToR8 : BaseIRTransform
{
	public static readonly ConvertI32ToR8 Instance = new();

	private ConvertI32ToR8() : base(IR.ConvertI32ToR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		var bits = transform.VirtualRegisters.AllocateR4();
		var result = context.Result;

		context.SetInstruction(ARM32.VMov2FP, bits, operand);
		context.AppendInstruction(ConvertIntegerFloat.Signed, result, bits);
	}
}
