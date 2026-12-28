// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM64.Intrinsic;
using Mosa.Runtime;

namespace Mosa.Compiler.ARM64.Transforms.Stack;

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
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.R2);
		var savedResult = transform.PhysicalRegisters.Allocate32(CPURegister.R7);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.R0);

		context.SetInstruction(ARM64.Mov32, savedResult, resultOperand);
		context.AppendInstruction(ARM64.Mov64, contextPointer, contextOperand);
		Restore(context, transform, contextPointer);
		context.AppendInstruction(ARM64.Cmp32, null, savedResult, Operand.Constant32_0);
		context.AppendInstruction(ARM64.CSet32, ConditionCode.NotEqual, result);
		context.AppendInstruction(ARM64.Ret);
		IntrinsicMethods.TerminateBlock(context);
	}

	internal static void Restore(Context context, Transform transform, Operand contextPointer)
	{
		var slotAddress = transform.PhysicalRegisters.Allocate64(CPURegister.R3);
		var value = transform.PhysicalRegisters.Allocate64(CPURegister.R4);
		var offset = transform.PhysicalRegisters.Allocate64(CPURegister.R5);
		var offset32 = transform.PhysicalRegisters.Allocate32(CPURegister.R5);
		var protectedFrame = transform.PhysicalRegisters.Allocate64(CPURegister.R1);

		IntrinsicMethods.Load(context, transform, transform.ExceptionRegister, contextPointer, ExceptionDispatchLayout.SavedExceptionOffset(8), false);
		IntrinsicMethods.Load(context, transform, transform.LeaveTargetRegister, contextPointer, ExceptionDispatchLayout.SavedLeaveTargetOffset(8), false);
		RestoreSlot(context, transform, protectedFrame, contextPointer, slotAddress, value, offset, offset32,
			ExceptionDispatchLayout.ContextSlotOffset(8), ExceptionDispatchLayout.PreviousContextOffset(8));
		RestoreSlot(context, transform, protectedFrame, contextPointer, slotAddress, value, offset, offset32,
			ExceptionDispatchLayout.ObjectSlotOffset(8), ExceptionDispatchLayout.PreviousObjectOffset(8));
		IntrinsicMethods.Load(context, transform, transform.LinkRegister, contextPointer, ExceptionDispatchLayout.SavedLinkOffset(8), false);
		IntrinsicMethods.Load(context, transform, transform.StackFrame, contextPointer, ExceptionDispatchLayout.FramePointerOffset(8), false);
		IntrinsicMethods.Load(context, transform, value, contextPointer, ExceptionDispatchLayout.StackPointerOffset, false);
		context.AppendInstruction(ARM64.Add64, transform.StackPointer, value, Operand.Constant64_0);
	}

	private static void RestoreSlot(Context context, Transform transform, Operand protectedFrame, Operand contextPointer,
		Operand slotAddress, Operand value, Operand offset, Operand offset32, int slotOffset, int previousOffset)
	{
		IntrinsicMethods.Load(context, transform, protectedFrame, contextPointer, ExceptionDispatchLayout.ProtectedFrameOffset(8), false);
		IntrinsicMethods.Load(context, transform, offset32, contextPointer, slotOffset, true);
		context.AppendInstruction(ARM64.Sxtw64, offset, offset32);
		context.AppendInstruction(ARM64.Add64, slotAddress, protectedFrame, offset);
		IntrinsicMethods.Load(context, transform, value, contextPointer, previousOffset, false);
		IntrinsicMethods.Store(context, transform, slotAddress, 0, value, false);
	}
}
