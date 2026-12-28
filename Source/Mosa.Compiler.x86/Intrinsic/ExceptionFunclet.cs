// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Runtime;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::CallExceptionFunclet")]
	private static void CallExceptionFunclet(Context context, Transform transform)
	{
		var resultOperand = context.Result;
		var targetOperand = context.Operand1;
		var protectedFrameOperand = context.Operand2;
		var contextOperand = context.Operand3;
		var contextSlotOffsetOperand = context.Operand4;
		var objectSlotOffsetOperand = context.Operand5;
		var exceptionOperand = context.GetOperand(5);

		var target = transform.PhysicalRegisters.Allocate32(CPURegister.EBX);
		var protectedFrame = transform.PhysicalRegisters.Allocate32(CPURegister.ECX);
		var contextPointer = transform.PhysicalRegisters.Allocate32(CPURegister.EDX);
		var slotAddress = transform.PhysicalRegisters.Allocate32(CPURegister.ESI);
		var previousValue = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);
		var stackPointer = transform.StackPointer;
		var stackFrame = transform.StackFrame;

		context.SetInstruction(X86.Mov32, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(X86.Mov32, target, targetOperand);
		context.AppendInstruction(X86.Mov32, protectedFrame, protectedFrameOperand);
		context.AppendInstruction(X86.Mov32, contextPointer, contextOperand);
		context.AppendInstruction(X86.MovLoad32, contextPointer, contextPointer, Operand.Constant32_0);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.Constant32_0, stackPointer);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(4), stackFrame);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.SavedExceptionOffset(4)), transform.ExceptionRegister);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.SavedLeaveTargetOffset(4)), transform.LeaveTargetRegister);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ContextSlotOffset(4)), contextSlotOffsetOperand);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ObjectSlotOffset(4)), objectSlotOffsetOperand);

		context.AppendInstruction(X86.Mov32, slotAddress, protectedFrame);
		context.AppendInstruction(X86.Add32, slotAddress, slotAddress, contextSlotOffsetOperand);
		context.AppendInstruction(X86.MovLoad32, previousValue, slotAddress, Operand.Constant32_0);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.PreviousContextOffset(4)), previousValue);
		context.AppendInstruction(X86.MovStore32, null, slotAddress, Operand.Constant32_0, contextPointer);
		context.AppendInstruction(X86.Mov32, slotAddress, protectedFrame);
		context.AppendInstruction(X86.Add32, slotAddress, slotAddress, objectSlotOffsetOperand);
		context.AppendInstruction(X86.MovLoad32, previousValue, slotAddress, Operand.Constant32_0);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.PreviousObjectOffset(4)), previousValue);
		context.AppendInstruction(X86.MovStore32, null, slotAddress, Operand.Constant32_0, transform.ExceptionRegister);

		context.AppendInstruction(X86.Mov32, stackFrame, protectedFrame);
		context.AppendInstruction(X86.Call, null, target);

		if (resultOperand != null)
		{
			context.AppendInstruction(IR.Gen, result);
			context.AppendInstruction(X86.Mov32, resultOperand, result);
		}
	}
}
