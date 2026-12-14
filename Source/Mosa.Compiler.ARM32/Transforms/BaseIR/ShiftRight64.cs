// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// ShiftRight64
/// </summary>
public sealed class ShiftRight64 : BaseIRTransform
{
	public static readonly ShiftRight64 Instance = new();

	private ShiftRight64() : base(IR.ShiftRight64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.SplitOperand(context.Result, out var resultLow, out var resultHigh);
		transform.SplitOperand(context.Operand1, out var op1L, out var op1H);
		transform.SplitOperand(context.Operand2, out var op2L, out var op2H);

		//shiftright64(long long, int):
		//		r0 (op1l), r1 (op1h), r2 (operand2)

		//rsb	v1, operand2, #32
		//subs	v2, operand2, #32
		//lsr	v3, op1l, operand2

		//lsl	v4, op1h, v1
		//orr	v5, v3, v4
		//lsr	v6, op1h, v2
		//orrpl	resultLow, v5, v6

		//lsr	resultHigh, op1h, operand2

		var v1 = transform.VirtualRegisters.Allocate32();
		var v2 = transform.VirtualRegisters.Allocate32();
		var v3 = transform.VirtualRegisters.Allocate32();
		var v4 = transform.VirtualRegisters.Allocate32();
		var highLeft = transform.VirtualRegisters.Allocate32();
		var highRight = transform.VirtualRegisters.Allocate32();
		var inputLow = transform.VirtualRegisters.Allocate32();
		var inputHigh = transform.VirtualRegisters.Allocate32();
		var shiftAmount = transform.VirtualRegisters.Allocate32();
		var shiftedLow = transform.VirtualRegisters.Allocate32();
		var shiftedHigh = transform.VirtualRegisters.Allocate32();

		op1L = MoveConstantToRegister(transform, context, op1L);
		op1H = MoveConstantToRegister(transform, context, op1H);
		op2L = MoveConstantToRegister(transform, context, op2L);

		context.SetInstruction(ARM32.Mov, inputLow, op1L);
		context.AppendInstruction(ARM32.Mov, inputHigh, op1H);
		context.AppendInstruction(ARM32.Mov, shiftAmount, op2L);
		context.AppendInstruction(ARM32.Rsb, v1, shiftAmount, Operand.Constant32_32);
		context.AppendInstruction(ARM32.Sub, InstructionOption.SetFlags, v2, shiftAmount, Operand.Constant32_32);
		context.AppendInstruction(ARM32.Lsr, v3, inputLow, shiftAmount);
		context.AppendInstruction(ARM32.Lsl, highLeft, inputHigh, v1);
		context.AppendInstruction(ARM32.Orr, v4, v3, highLeft);
		context.AppendInstruction(ARM32.Lsr, highRight, inputHigh, v2);
		context.AppendInstruction(ARM32.Orr, ConditionCode.Positive, shiftedLow, v4, highRight);
		context.AppendInstruction(ARM32.Lsr, shiftedHigh, inputHigh, shiftAmount);
		context.AppendInstruction(ARM32.Mov, resultLow, shiftedLow);
		context.AppendInstruction(ARM32.Mov, resultHigh, shiftedHigh);
	}
}
