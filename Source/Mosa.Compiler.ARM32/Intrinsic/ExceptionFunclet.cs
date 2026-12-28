// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM32.Transforms;
using Mosa.Runtime;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::CallExceptionFunclet")]
	private static void CallExceptionFunclet(Context context, Transform transform)
	{
		var resultOperand = context.Result;
		var targetOperand = context.Operand1;
		var protectedFrameOperand = context.Operand2;
		var contextOperand = context.Operand3;
		var contextSlotOffsetOperand = context.Operand4;
		var objectSlotOffsetOperand = context.Operand5;
		var exceptionOperand = context.GetOperand(5);

		var target = transform.PhysicalRegisters.Allocate32(CPURegister.R10);
		var protectedFrame = transform.PhysicalRegisters.Allocate32(CPURegister.R1);
		var contextPointer = transform.PhysicalRegisters.Allocate32(CPURegister.R2);
		var slotAddress = transform.PhysicalRegisters.Allocate32(CPURegister.R3);
		var value = transform.PhysicalRegisters.Allocate32(CPURegister.R4);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		var exception = transform.PhysicalRegisters.Allocate32(CPURegister.R5);
		var contextReference = transform.PhysicalRegisters.Allocate32(CPURegister.R6);
		var slotOffset = transform.PhysicalRegisters.Allocate32(CPURegister.R7);

		context.SetInstruction(ARM32.Nop);
		Materialize(context, transform, exception, exceptionOperand);
		Materialize(context, transform, target, targetOperand);
		Materialize(context, transform, protectedFrame, protectedFrameOperand);
		Materialize(context, transform, contextReference, contextOperand);

		context.AppendInstruction(ARM32.Mov, transform.ExceptionRegister, exception);
		context.AppendInstruction(ARM32.Mov, contextPointer, contextReference);
		Load(context, transform, contextPointer, contextPointer, 0);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.StackPointerOffset, transform.StackPointer);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.FramePointerOffset(4), transform.StackFrame);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.LinkRegisterOffset(4), transform.LinkRegister);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.SavedExceptionOffset(4), transform.ExceptionRegister);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.SavedLeaveTargetOffset(4), transform.LeaveTargetRegister);

		Materialize(context, transform, slotOffset, contextSlotOffsetOperand);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.ContextSlotOffset(4), slotOffset);
		SaveSlot(context, transform, protectedFrame, contextPointer, slotAddress, value,
			slotOffset, ExceptionDispatchLayout.PreviousContextOffset(4), contextPointer);

		Materialize(context, transform, slotOffset, objectSlotOffsetOperand);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.ObjectSlotOffset(4), slotOffset);
		SaveSlot(context, transform, protectedFrame, contextPointer, slotAddress, value,
			slotOffset, ExceptionDispatchLayout.PreviousObjectOffset(4), transform.ExceptionRegister);

		context.AppendInstruction(ARM32.Mov, transform.StackFrame, protectedFrame);
		context.AppendInstruction(BranchLinkRegister.Instance, null, target);

		if (resultOperand != null)
			context.AppendInstruction(ARM32.Mov, resultOperand, result);
	}

	internal static void Load(Context context, Transform transform, Operand result, Operand address, int offset)
	{
		context.AppendInstruction(ARM32.Ldr32, result, address, Operand.CreateConstant32((uint)offset));
		context.Options = InstructionOption.UpDirection;
	}

	internal static void Store(Context context, Transform transform, Operand address, int offset, Operand value)
	{
		if (value.IsConstant)
		{
			var source = transform.VirtualRegisters.Allocate32();
			Materialize(context, transform, source, value);
			value = source;
		}

		context.AppendInstruction(ARM32.Str32, null, address, Operand.CreateConstant32((uint)offset), value);
		context.Options = InstructionOption.UpDirection;
	}

	private static void Materialize(Context context, Transform transform, Operand destination, Operand value)
	{
		if (!value.IsConstant)
		{
			context.AppendInstruction(ARM32.Mov, destination, value);
			return;
		}

		var bits = value.ConstantUnsigned32;
		context.AppendInstruction(ARM32.Movw, destination, value.IsResolvedConstant ? Operand.CreateConstant32(bits & 0xFFFF) : value);
		if (!value.IsResolvedConstant || (bits >> 16) != 0)
			context.AppendInstruction(ARM32.Movt, destination, destination, value.IsResolvedConstant ? Operand.CreateConstant32(bits >> 16) : value);
	}

	private static void SaveSlot(Context context, Transform transform, Operand protectedFrame, Operand contextPointer,
		Operand slotAddress, Operand value, Operand slotOffset, int previousOffset, Operand newValue)
	{
		context.AppendInstruction(ARM32.Mov, slotAddress, protectedFrame);
		context.AppendInstruction(ARM32.Add, slotAddress, slotAddress, slotOffset);
		Load(context, transform, value, slotAddress, 0);
		Store(context, transform, contextPointer, previousOffset, value);
		Store(context, transform, slotAddress, 0, newValue);
	}
}
