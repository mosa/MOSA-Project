// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.BaseIR;

public sealed class MulHu64 : BaseIRTransform
{
	public static readonly MulHu64 Instance = new();

	private MulHu64() : base(IR.MulHu64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.SplitOperand(context.Result, out var resultLow, out var resultHigh);
		transform.SplitOperand(context.Operand1, out var aLow, out var aHigh);
		transform.SplitOperand(context.Operand2, out var bLow, out var bHigh);

		var p00Low = transform.VirtualRegisters.Allocate32();
		var p00High = transform.VirtualRegisters.Allocate32();
		var p01Low = transform.VirtualRegisters.Allocate32();
		var p01High = transform.VirtualRegisters.Allocate32();
		var p10Low = transform.VirtualRegisters.Allocate32();
		var p10High = transform.VirtualRegisters.Allocate32();
		var p11Low = transform.VirtualRegisters.Allocate32();
		var p11High = transform.VirtualRegisters.Allocate32();
		var middle1 = transform.VirtualRegisters.Allocate32();
		var middle2 = transform.VirtualRegisters.Allocate32();
		var carry1Byte = transform.VirtualRegisters.Allocate32();
		var carry2Byte = transform.VirtualRegisters.Allocate32();
		var carry1 = transform.VirtualRegisters.Allocate32();
		var carry2 = transform.VirtualRegisters.Allocate32();
		var carries = transform.VirtualRegisters.Allocate32();
		var low1 = transform.VirtualRegisters.Allocate32();
		var high1 = transform.VirtualRegisters.Allocate32();
		var low2 = transform.VirtualRegisters.Allocate32();
		var high2 = transform.VirtualRegisters.Allocate32();

		context.SetInstruction2(X86.Mul32, p00Low, p00High, aLow, bLow);
		context.AppendInstruction2(X86.Mul32, p01Low, p01High, aLow, bHigh);
		context.AppendInstruction2(X86.Mul32, p10Low, p10High, aHigh, bLow);
		context.AppendInstruction2(X86.Mul32, p11Low, p11High, aHigh, bHigh);

		// The two carries from the middle word contribute to the high 64 bits.
		context.AppendInstruction(X86.Add32, middle1, p00High, p01Low);
		context.AppendInstruction(X86.Setcc, ConditionCode.Carry, carry1Byte);
		context.AppendInstruction(X86.Movzx8To32, carry1, carry1Byte);
		context.AppendInstruction(X86.Add32, middle2, middle1, p10Low);
		context.AppendInstruction(X86.Setcc, ConditionCode.Carry, carry2Byte);
		context.AppendInstruction(X86.Movzx8To32, carry2, carry2Byte);
		context.AppendInstruction(X86.Add32, carries, carry1, carry2);

		context.AppendInstruction(X86.Add32, low1, p11Low, p01High);
		context.AppendInstruction(X86.Adc32, high1, p11High, Operand.Constant32_0);
		context.AppendInstruction(X86.Add32, low2, low1, p10High);
		context.AppendInstruction(X86.Adc32, high2, high1, Operand.Constant32_0);
		context.AppendInstruction(X86.Add32, resultLow, low2, carries);
		context.AppendInstruction(X86.Adc32, resultHigh, high2, Operand.Constant32_0);
	}
}
