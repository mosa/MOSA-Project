// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM32.Intrinsic;
using Mosa.Runtime;

namespace Mosa.Compiler.ARM32.Transforms.Stack;

/// <summary>
/// Restores the dispatcher frame and returns from an exception funclet.
/// </summary>
public sealed class ExceptionFuncletReturn : BaseTransform
{
	public static readonly ExceptionFuncletReturn Instance = new();

	private ExceptionFuncletReturn() : base(IR.ExceptionFuncletReturn, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform)
	{
		var resultOperand = context.Operand1;
		var contextOperand = context.Operand2;
		var contextPointer = transform.PhysicalRegisters.Allocate32(CPURegister.R2);
		var savedResult = transform.PhysicalRegisters.Allocate32(CPURegister.R7);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.R0);

		context.SetInstruction(ARM32.Mov, savedResult, resultOperand);
		context.AppendInstruction(ARM32.Mov, contextPointer, contextOperand);
		Restore(context, transform, contextPointer);
		context.AppendInstruction(ARM32.Cmp, InstructionOption.SetFlags, null, savedResult, Operand.Constant32_0);
		context.AppendInstruction(ARM32.Mov, ConditionCode.Equal, result, Operand.Constant32_0);
		context.AppendInstruction(ARM32.Mov, ConditionCode.NotEqual, result, Operand.CreateConstant32(1));
		context.AppendInstruction(ARM32.Bx, null, transform.LinkRegister);
		IntrinsicMethods.TerminateBlock(context);
	}

	internal static void Restore(Context context, Transform transform, Operand contextPointer)
	{
		var slotAddress = transform.PhysicalRegisters.Allocate32(CPURegister.R3);
		var value = transform.PhysicalRegisters.Allocate32(CPURegister.R4);
		var protectedFrame = transform.PhysicalRegisters.Allocate32(CPURegister.R1);

		IntrinsicMethods.Load(context, transform, transform.ExceptionRegister, contextPointer, ExceptionDispatchLayout.SavedExceptionOffset(4));
		IntrinsicMethods.Load(context, transform, transform.LeaveTargetRegister, contextPointer, ExceptionDispatchLayout.SavedLeaveTargetOffset(4));
		RestoreSlot(context, transform, protectedFrame, contextPointer, slotAddress, value,
			ExceptionDispatchLayout.ContextSlotOffset(4), ExceptionDispatchLayout.PreviousContextOffset(4));
		RestoreSlot(context, transform, protectedFrame, contextPointer, slotAddress, value,
			ExceptionDispatchLayout.ObjectSlotOffset(4), ExceptionDispatchLayout.PreviousObjectOffset(4));
		IntrinsicMethods.Load(context, transform, transform.LinkRegister, contextPointer, ExceptionDispatchLayout.SavedLinkOffset(4));
		IntrinsicMethods.Load(context, transform, transform.StackFrame, contextPointer, ExceptionDispatchLayout.FramePointerOffset(4));
		IntrinsicMethods.Load(context, transform, transform.StackPointer, contextPointer, ExceptionDispatchLayout.StackPointerOffset);
	}

	private static void RestoreSlot(Context context, Transform transform, Operand protectedFrame, Operand contextPointer,
		Operand slotAddress, Operand value, int slotOffset, int previousOffset)
	{
		IntrinsicMethods.Load(context, transform, protectedFrame, contextPointer, ExceptionDispatchLayout.ProtectedFrameOffset(4));
		IntrinsicMethods.Load(context, transform, slotAddress, contextPointer, slotOffset);
		context.AppendInstruction(ARM32.Add, slotAddress, protectedFrame, slotAddress);
		IntrinsicMethods.Load(context, transform, value, contextPointer, previousOffset);
		IntrinsicMethods.Store(context, transform, slotAddress, 0, value);
	}
}
