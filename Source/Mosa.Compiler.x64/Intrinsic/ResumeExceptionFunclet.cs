// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Runtime;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::ResumeExceptionFunclet")]
	private static void ResumeExceptionFunclet(Context context, Transform transform)
	{
		var contextOperand = context.Operand1;
		var statusOperand = context.Operand2;
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.RAX);
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.R10);
		var value = transform.PhysicalRegisters.Allocate64(CPURegister.R12);
		var slotAddress = transform.PhysicalRegisters.Allocate64(CPURegister.R11);
		var offset = transform.PhysicalRegisters.Allocate64(CPURegister.R13);
		var offset32 = transform.PhysicalRegisters.Allocate32(CPURegister.R13);
		var stackPointer = transform.StackPointer;
		var stackFrame = transform.StackFrame;

		context.SetInstruction(X64.Mov64, contextPointer, contextOperand);
		context.AppendInstruction(X64.MovStore32, null, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.CompletionStatusOffset(8)), statusOperand);
		context.AppendInstruction(X64.Mov32, result, Operand.Constant32_0);
		context.AppendInstruction(X64.MovLoad64, transform.ExceptionRegister, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.SavedExceptionOffset(8)));
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.ProtectedFrameOffset(8)));
		context.AppendInstruction(X64.MovLoad32, offset32, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ContextSlotOffset(8)));
		context.AppendInstruction(X64.Movsx32To64, offset, offset32);
		context.AppendInstruction(X64.Mov64, slotAddress, value);
		context.AppendInstruction(X64.Add64, slotAddress, slotAddress, offset);
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.PreviousContextOffset(8)));
		context.AppendInstruction(X64.MovStore64, null, slotAddress, Operand.Constant64_0, value);
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.ProtectedFrameOffset(8)));
		context.AppendInstruction(X64.MovLoad32, offset32, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ObjectSlotOffset(8)));
		context.AppendInstruction(X64.Movsx32To64, offset, offset32);
		context.AppendInstruction(X64.Mov64, slotAddress, value);
		context.AppendInstruction(X64.Add64, slotAddress, slotAddress, offset);
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.PreviousObjectOffset(8)));
		context.AppendInstruction(X64.MovStore64, null, slotAddress, Operand.Constant64_0, value);
		context.AppendInstruction(X64.MovLoad64, transform.LeaveTargetRegister, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.SavedLeaveTargetOffset(8)));
		context.AppendInstruction(X64.MovLoad64, stackFrame, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.FramePointerOffset(8)));
		context.AppendInstruction(X64.MovLoad64, stackPointer, contextPointer, Operand.Constant64_0);
		context.AppendInstruction(X64.Sub64, stackPointer, stackPointer, Operand.CreateConstant64(8));
		context.AppendInstruction(X64.Ret);

		TerminateBlock(context);
	}

	internal static void TerminateBlock(Context context)
	{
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
