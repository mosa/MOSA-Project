// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Runtime;

namespace Mosa.Compiler.RISCV64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::CallExceptionFunclet")]
	private static void CallExceptionFunclet(Context context, Transform transform)
	{
		var resultOperand = context.Result;
		var targetOperand = context.Operand1;
		var protectedFrameOperand = context.Operand2;
		var contextOperand = context.Operand3;
		var contextSlotOffsetOperand = context.Operand4;
		var objectSlotOffsetOperand = context.Operand5;
		var exceptionOperand = context.GetOperand(5);
		var target = transform.PhysicalRegisters.Allocate64(CPURegister.A0);
		var protectedFrame = transform.PhysicalRegisters.Allocate64(CPURegister.A1);
		var contextReference = transform.PhysicalRegisters.Allocate64(CPURegister.A2);
		var contextSlotOffset = transform.PhysicalRegisters.Allocate32(CPURegister.A3);
		var objectSlotOffset = transform.PhysicalRegisters.Allocate32(CPURegister.A4);
		var exception = transform.PhysicalRegisters.Allocate64(CPURegister.A5);
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.T3);
		var slotAddress = transform.PhysicalRegisters.Allocate64(CPURegister.T4);
		var value = transform.PhysicalRegisters.Allocate64(CPURegister.T5);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.A0);

		context.Empty();
		MaterializePointer(context, exception, exceptionOperand);
		MaterializePointer(context, target, targetOperand);
		MaterializePointer(context, protectedFrame, protectedFrameOperand);
		MaterializePointer(context, contextReference, contextOperand);
		MaterializePointer(context, contextSlotOffset, contextSlotOffsetOperand);
		context.AppendInstruction(RISCV64.Addiw, contextSlotOffset, contextSlotOffset, Operand.Constant64_0);
		MaterializePointer(context, objectSlotOffset, objectSlotOffsetOperand);
		context.AppendInstruction(RISCV64.Addiw, objectSlotOffset, objectSlotOffset, Operand.Constant64_0);

		context.AppendInstruction(RISCV64.Addi, transform.ExceptionRegister, exception, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Addi, contextPointer, contextReference, Operand.Constant64_0);
		Load(context, transform, contextPointer, contextPointer, ExceptionDispatchLayout.StackPointerOffset, false);
		context.AppendInstruction(RISCV64.Addi, value, transform.StackPointer, Operand.Constant64_0);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.StackPointerOffset, value, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.FramePointerOffset(8), transform.StackFrame, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.LinkRegisterOffset(8), transform.LinkRegister, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.SavedExceptionOffset(8), transform.ExceptionRegister, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.SavedLeaveTargetOffset(8), transform.LeaveTargetRegister, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.ContextSlotOffset(8), contextSlotOffset, true);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.ObjectSlotOffset(8), objectSlotOffset, true);
		SaveSlot(context, transform, protectedFrame, contextPointer, slotAddress, value,
			contextSlotOffset, ExceptionDispatchLayout.PreviousContextOffset(8), contextPointer);
		SaveSlot(context, transform, protectedFrame, contextPointer, slotAddress, value,
			objectSlotOffset, ExceptionDispatchLayout.PreviousObjectOffset(8), transform.ExceptionRegister);

		context.AppendInstruction(RISCV64.Addi, transform.StackFrame, protectedFrame, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.CallRegister, null, target);
		if (resultOperand != null)
			context.AppendInstruction(RISCV64.Addiw, resultOperand, result, Operand.Constant64_0);
	}

	private static void SaveSlot(Context context, Transform transform, Operand protectedFrame, Operand contextPointer,
		Operand slotAddress, Operand value, Operand slotOffset, int previousOffset, Operand newValue)
	{
		context.AppendInstruction(RISCV64.Add, slotAddress, protectedFrame, slotOffset);
		Load(context, transform, value, slotAddress, 0, false);
		Store(context, transform, contextPointer, previousOffset, value, false);
		Store(context, transform, slotAddress, 0, newValue, false);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ResumeExceptionFunclet")]
	private static void ResumeExceptionFunclet(Context context, Transform transform)
	{
		var contextOperand = context.Operand1;
		var statusOperand = context.Operand2;
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.T3);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.A0);

		context.SetInstruction(RISCV64.Addi, contextPointer, contextOperand, Operand.Constant64_0);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.CompletionStatusOffset(8), statusOperand, true);
		context.AppendInstruction(RISCV64.Addi, result, transform.PhysicalRegisters.Allocate64(CPURegister.Zero), Operand.Constant64_0);
		RestoreDispatcher(context, transform, contextPointer);
		context.AppendInstruction(RISCV64.Ret);
		TerminateBlock(context);
	}

	internal static void RestoreDispatcher(Context context, Transform transform, Operand contextPointer)
	{
		var slotAddress = transform.PhysicalRegisters.Allocate64(CPURegister.T4);
		var value = transform.PhysicalRegisters.Allocate64(CPURegister.T5);
		var offset = transform.PhysicalRegisters.Allocate64(CPURegister.T0);
		var protectedFrame = transform.PhysicalRegisters.Allocate64(CPURegister.T6);

		Load(context, transform, transform.ExceptionRegister, contextPointer, ExceptionDispatchLayout.SavedExceptionOffset(8), false);
		Load(context, transform, transform.LeaveTargetRegister, contextPointer, ExceptionDispatchLayout.SavedLeaveTargetOffset(8), false);
		RestoreSlot(context, transform, protectedFrame, contextPointer, slotAddress, value, offset,
			ExceptionDispatchLayout.ContextSlotOffset(8), ExceptionDispatchLayout.PreviousContextOffset(8));
		RestoreSlot(context, transform, protectedFrame, contextPointer, slotAddress, value, offset,
			ExceptionDispatchLayout.ObjectSlotOffset(8), ExceptionDispatchLayout.PreviousObjectOffset(8));
		Load(context, transform, transform.LinkRegister, contextPointer, ExceptionDispatchLayout.SavedLinkOffset(8), false);
		Load(context, transform, transform.StackFrame, contextPointer, ExceptionDispatchLayout.FramePointerOffset(8), false);
		Load(context, transform, value, contextPointer, ExceptionDispatchLayout.StackPointerOffset, false);
		context.AppendInstruction(RISCV64.Addi, transform.StackPointer, value, Operand.Constant64_0);
	}

	private static void RestoreSlot(Context context, Transform transform, Operand protectedFrame, Operand contextPointer,
		Operand slotAddress, Operand value, Operand offset, int slotOffset, int previousOffset)
	{
		Load(context, transform, protectedFrame, contextPointer, ExceptionDispatchLayout.ProtectedFrameOffset(8), false);
		Load(context, transform, offset, contextPointer, slotOffset, true);
		context.AppendInstruction(RISCV64.Add, slotAddress, protectedFrame, offset);
		Load(context, transform, value, contextPointer, previousOffset, false);
		Store(context, transform, slotAddress, 0, value, false);
	}

	internal static void Load(Context context, Transform transform, Operand result, Operand address, int offset, bool is32Bit)
	{
		var instruction = is32Bit ? RISCV64.Lw : RISCV64.Ld;
		context.AppendInstruction(instruction, result, address, Operand.CreateConstant64((ulong)offset));
	}

	internal static void Store(Context context, Transform transform, Operand address, int offset, Operand value, bool is32Bit)
	{
		if (value.IsConstant)
		{
			var source = is32Bit
				? transform.PhysicalRegisters.Allocate32(CPURegister.T5)
				: transform.PhysicalRegisters.Allocate64(CPURegister.T5);
			MaterializePointer(context, source, value);
			value = source;
		}
		var instruction = is32Bit ? RISCV64.Sw : RISCV64.Sd;
		context.AppendInstruction(instruction, null, address, Operand.CreateConstant64((ulong)offset), value);
	}
}
