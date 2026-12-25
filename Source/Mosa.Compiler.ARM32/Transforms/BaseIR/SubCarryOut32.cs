// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// SubCarryOut32
/// </summary>
public sealed class SubCarryOut32 : BaseIRTransform
{
	public static readonly SubCarryOut32 Instance = new();

	private SubCarryOut32() : base(IR.SubCarryOut32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var result2 = context.Result2;
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;

		operand1 = MoveConstantToRegister(transform, context, operand1);
		operand2 = MoveConstantToRegisterOrImmediate(transform, context, operand2);

		context.SetInstruction(ARM32.Sub, InstructionOption.SetFlags, result, operand1, operand2);
		// ARM sets C when subtraction does not borrow; IR reports the borrow.
		MaterializeCondition(context, transform, ConditionCode.NoCarry, result2);
	}
}
