// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Runtime;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::CallExceptionFunclet")]
	private static void CallExceptionFunclet(Context context, Transform transform)
	{
		var resultOperand = context.Result;
		var targetOperand = context.Operand1;
		var protectedFrameOperand = context.Operand2;
		var contextOperand = context.Operand3;
		var contextSlotOffsetOperand = context.Operand4;
		var objectSlotOffsetOperand = context.Operand5;
		var exceptionOperand = context.GetOperand(5);

		var target = transform.PhysicalRegisters.Allocate64(CPURegister.R8);
		var protectedFrame = transform.PhysicalRegisters.Allocate64(CPURegister.R9);
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.R10);
		var slotAddress = transform.PhysicalRegisters.Allocate64(CPURegister.R11);
		var previousValue = transform.PhysicalRegisters.Allocate64(CPURegister.R12);
		var offset = transform.PhysicalRegisters.Allocate64(CPURegister.R13);
		var offset32 = transform.PhysicalRegisters.Allocate32(CPURegister.R13);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.RAX);
		var stackPointer = transform.StackPointer;
		var stackFrame = transform.StackFrame;

		context.SetInstruction(X64.Mov64, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(X64.Mov64, target, targetOperand);
		context.AppendInstruction(X64.Mov64, protectedFrame, protectedFrameOperand);
		context.AppendInstruction(X64.Mov64, contextPointer, contextOperand);
		context.AppendInstruction(X64.MovLoad64, contextPointer, contextPointer, Operand.Constant64_0);
		context.AppendInstruction(X64.MovStore64, null, contextPointer, Operand.Constant64_0, stackPointer);
		context.AppendInstruction(X64.MovStore64, null, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.FramePointerOffset(8)), stackFrame);
		context.AppendInstruction(X64.MovStore64, null, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.SavedExceptionOffset(8)), transform.ExceptionRegister);
		context.AppendInstruction(X64.MovStore64, null, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.SavedLeaveTargetOffset(8)), transform.LeaveTargetRegister);
		context.AppendInstruction(X64.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ContextSlotOffset(8)), contextSlotOffsetOperand);
		context.AppendInstruction(X64.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ObjectSlotOffset(8)), objectSlotOffsetOperand);

		context.AppendInstruction(X64.Mov64, slotAddress, protectedFrame);
		context.AppendInstruction(X64.Movsx32To64, offset, contextSlotOffsetOperand);
		context.AppendInstruction(X64.Add64, slotAddress, slotAddress, offset);
		context.AppendInstruction(X64.MovLoad64, previousValue, slotAddress, Operand.Constant64_0);
		context.AppendInstruction(X64.MovStore64, null, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.PreviousContextOffset(8)), previousValue);
		context.AppendInstruction(X64.MovStore64, null, slotAddress, Operand.Constant64_0, contextPointer);
		context.AppendInstruction(X64.Mov64, slotAddress, protectedFrame);
		context.AppendInstruction(X64.Movsx32To64, offset, objectSlotOffsetOperand);
		context.AppendInstruction(X64.Add64, slotAddress, slotAddress, offset);
		context.AppendInstruction(X64.MovLoad64, previousValue, slotAddress, Operand.Constant64_0);
		context.AppendInstruction(X64.MovStore64, null, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.PreviousObjectOffset(8)), previousValue);
		context.AppendInstruction(X64.MovStore64, null, slotAddress, Operand.Constant64_0, transform.ExceptionRegister);

		context.AppendInstruction(X64.Mov64, stackFrame, protectedFrame);
		context.AppendInstruction(X64.Call, null, target);

		if (resultOperand != null)
		{
			context.AppendInstruction(IR.Gen, result);
			context.AppendInstruction(X64.Mov32, resultOperand, result);
		}
	}
}
