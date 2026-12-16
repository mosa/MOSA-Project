// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// ConvertU32ToR4
/// </summary>
public sealed class ConvertU32ToR4 : BaseIRTransform
{
	public static readonly ConvertU32ToR4 Instance = new();

	private ConvertU32ToR4() : base(IR.ConvertU32ToR4, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		var bits = transform.VirtualRegisters.AllocateR4();
		var result = context.Result;

		context.SetInstruction(ARM32.VMov2FP, bits, operand);
		context.AppendInstruction(ConvertIntegerFloat.Unsigned, result, bits);
	}
}
