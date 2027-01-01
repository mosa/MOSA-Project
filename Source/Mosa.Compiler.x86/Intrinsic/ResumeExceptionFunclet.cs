// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Runtime;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::ResumeExceptionFunclet")]
	private static void ResumeExceptionFunclet(Context context, Transform transform)
	{
		var contextOperand = context.Operand1;
		var statusOperand = context.Operand2;
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);
		var contextPointer = transform.PhysicalRegisters.Allocate32(CPURegister.ECX);
		var value = transform.PhysicalRegisters.Allocate32(CPURegister.EDX);
		var slotAddress = transform.PhysicalRegisters.Allocate32(CPURegister.ESI);
		var stackPointer = transform.StackPointer;
		var stackFrame = transform.StackFrame;

		context.SetInstruction(X86.Mov32, contextPointer, contextOperand);
		context.AppendInstruction(X86.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.CompletionStatusOffset(4)), statusOperand);
		context.AppendInstruction(X86.Mov32, result, Operand.Constant32_0);
		context.AppendInstruction(X86.MovLoad32, transform.ExceptionRegister, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.SavedExceptionOffset(4)));
		context.AppendInstruction(X86.MovLoad32, slotAddress, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ProtectedFrameOffset(4)));
		context.AppendInstruction(X86.MovLoad32, stackFrame, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ContextSlotOffset(4)));
		context.AppendInstruction(X86.MovLoad32, value, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.PreviousContextOffset(4)));
		context.AppendInstruction(X86.MovStore32, null, slotAddress, stackFrame, value);
		context.AppendInstruction(X86.MovLoad32, stackFrame, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ObjectSlotOffset(4)));
		context.AppendInstruction(X86.MovLoad32, value, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.PreviousObjectOffset(4)));
		context.AppendInstruction(X86.MovStore32, null, slotAddress, stackFrame, value);
		context.AppendInstruction(X86.MovLoad32, transform.LeaveTargetRegister, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.SavedLeaveTargetOffset(4)));
		context.AppendInstruction(X86.MovLoad32, stackFrame, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.FramePointerOffset(4)));
		context.AppendInstruction(X86.MovLoad32, stackPointer, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.StackPointerOffset));
		context.AppendInstruction(X86.Sub32, stackPointer, stackPointer, Operand.CreateConstant32(4));
		context.AppendInstruction(X86.Ret);

		context.GotoNext();
		while (!context.IsBlockEndInstruction)
		{
			if (!context.IsEmpty)
				context.Empty();
			context.GotoNext();
		}

		foreach (var next in context.Block.NextBlocks)
			next.PreviousBlocks.Remove(context.Block);
		context.Block.NextBlocks.Clear();
	}
}
