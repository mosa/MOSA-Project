// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// ConvertU32ToR8
/// </summary>
public sealed class ConvertU32ToR8 : BaseIRTransform
{
	public static readonly ConvertU32ToR8 Instance = new();

	private ConvertU32ToR8() : base(IR.ConvertU32ToR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var bits = transform.VirtualRegisters.AllocateR8();

		context.SetInstruction(ARM32.VMov2FP, bits, operand1);
		context.AppendInstruction(ARM32.VConvertU32ToR8, result, bits);
	}
}
