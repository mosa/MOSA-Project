// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM64.Transforms;
using Mosa.Runtime;

namespace Mosa.Compiler.ARM64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::CallExceptionFunclet")]
	private static void CallExceptionFunclet(Context context, Transform transform)
	{
		var resultOperand = context.Result;
		var targetOperand = context.Operand1;
		var protectedFrameOperand = context.Operand2;
		var contextOperand = context.Operand3;
		var contextSlotOffsetOperand = context.Operand4;
		var objectSlotOffsetOperand = context.Operand5;
		var exceptionOperand = context.GetOperand(5);

		var target = transform.PhysicalRegisters.Allocate64(CPURegister.R10);
		var protectedFrame = transform.PhysicalRegisters.Allocate64(CPURegister.R1);
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.R2);
		var slotAddress = transform.PhysicalRegisters.Allocate64(CPURegister.R3);
		var value = transform.PhysicalRegisters.Allocate64(CPURegister.R4);
		var offset = transform.PhysicalRegisters.Allocate64(CPURegister.R5);
		var offset32 = transform.PhysicalRegisters.Allocate32(CPURegister.R5);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		var exception = transform.PhysicalRegisters.Allocate64(CPURegister.R6);
		var contextReference = transform.PhysicalRegisters.Allocate64(CPURegister.R11);
		var contextSlotOffset = transform.PhysicalRegisters.Allocate32(CPURegister.R12);
		var objectSlotOffset = transform.PhysicalRegisters.Allocate32(CPURegister.R13);

		context.SetInstruction(ARM64.Nop);
		Materialize(context, transform, exception, exceptionOperand, false);
		Materialize(context, transform, target, targetOperand, false);
		Materialize(context, transform, protectedFrame, protectedFrameOperand, false);
		Materialize(context, transform, contextReference, contextOperand, false);
		Materialize(context, transform, contextSlotOffset, contextSlotOffsetOperand, true);
		Materialize(context, transform, objectSlotOffset, objectSlotOffsetOperand, true);

		context.AppendInstruction(ARM64.Mov64, transform.ExceptionRegister, exception);
		context.AppendInstruction(ARM64.Mov64, contextPointer, contextReference);
		Load(context, transform, contextPointer, contextPointer, ExceptionDispatchLayout.StackPointerOffset, false);
		context.AppendInstruction(ARM64.Add64, value, transform.StackPointer, Operand.Constant64_0);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.StackPointerOffset, value, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.FramePointerOffset(8), transform.StackFrame, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.LinkRegisterOffset(8), transform.LinkRegister, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.SavedExceptionOffset(8), transform.ExceptionRegister, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.SavedLeaveTargetOffset(8), transform.LeaveTargetRegister, false);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.ContextSlotOffset(8), contextSlotOffset, true);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.ObjectSlotOffset(8), objectSlotOffset, true);

		SaveSlot(context, transform, protectedFrame, contextPointer, slotAddress, value, offset, offset32,
			contextSlotOffset, ExceptionDispatchLayout.PreviousContextOffset(8), contextPointer);
		SaveSlot(context, transform, protectedFrame, contextPointer, slotAddress, value, offset, offset32,
			objectSlotOffset, ExceptionDispatchLayout.PreviousObjectOffset(8), transform.ExceptionRegister);

		context.AppendInstruction(ARM64.Mov64, transform.StackFrame, protectedFrame);
		context.AppendInstruction(ARM64.Blr, null, target);

		if (resultOperand != null)
			context.AppendInstruction(ARM64.Mov32, resultOperand, result);
	}

	internal static void Load(Context context, Transform transform, Operand result, Operand address, int offset, bool is32Bit)
	{
		var instruction = is32Bit ? ARM64.Ldr32 : ARM64.Ldr64;
		var constant = is32Bit ? Operand.CreateConstant32(offset) : Operand.CreateConstant64((ulong)offset);
		context.AppendInstruction(instruction, result, address, constant);
	}

	internal static void Store(Context context, Transform transform, Operand address, int offset, Operand value, bool is32Bit)
	{
		var instruction = is32Bit ? ARM64.Str32 : ARM64.Str64;
		var constant = is32Bit ? Operand.CreateConstant32(offset) : Operand.CreateConstant64((ulong)offset);
		if (value.IsConstant)
		{
			var source = is32Bit ? transform.VirtualRegisters.Allocate32() : transform.VirtualRegisters.Allocate64();
			Materialize(context, transform, source, value, is32Bit);
			value = source;
		}

		context.AppendInstruction(instruction, null, address, constant, value);
	}

	private static void Materialize(Context context, Transform transform, Operand destination, Operand value, bool is32Bit)
	{
		if (!value.IsConstant)
		{
			context.AppendInstruction(is32Bit ? ARM64.Mov32 : ARM64.Mov64, destination, value);
			return;
		}

		var bits = value.ConstantUnsigned64;
		context.AppendInstruction(is32Bit ? ARM64.Movw32 : ARM64.Movw64, destination,
			value.IsResolvedConstant ? Operand.CreateConstant32((uint)(bits & 0xFFFF)) : value);
		if (!value.IsResolvedConstant || ((bits >> 16) & 0xFFFF) != 0)
			context.AppendInstruction(is32Bit ? ARM64.Movt32 : ARM64.Movt64, destination, destination,
				value.IsResolvedConstant ? Operand.CreateConstant32((uint)((bits >> 16) & 0xFFFF)) : value);
		if (!is32Bit && (!value.IsResolvedConstant || ((bits >> 32) & 0xFFFF) != 0))
			context.AppendInstruction(ARM64.Movt64Lsl32, destination, destination,
				value.IsResolvedConstant ? Operand.CreateConstant32((uint)((bits >> 32) & 0xFFFF)) : value);
		if (!is32Bit && (!value.IsResolvedConstant || ((bits >> 48) & 0xFFFF) != 0))
			context.AppendInstruction(ARM64.Movt64Lsl48, destination, destination,
				value.IsResolvedConstant ? Operand.CreateConstant32((uint)(bits >> 48)) : value);
	}

	private static void SaveSlot(Context context, Transform transform, Operand protectedFrame, Operand contextPointer,
		Operand slotAddress, Operand value, Operand offset, Operand offset32, Operand slotOffset,
		int previousOffset, Operand newValue)
	{
		context.AppendInstruction(ARM64.Mov32, offset32, slotOffset);
		context.AppendInstruction(ARM64.Sxtw64, offset, offset32);
		context.AppendInstruction(ARM64.Add64, slotAddress, protectedFrame, offset);
		Load(context, transform, value, slotAddress, 0, false);
		Store(context, transform, contextPointer, previousOffset, value, false);
		Store(context, transform, slotAddress, 0, newValue, false);
	}
}
