// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::LocalHandlerJump")]
	private static void LocalHandlerJump(Context context, Transform transform)
	{
		var target = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);
		var frame = transform.PhysicalRegisters.Allocate32(CPURegister.ECX);
		var stackPointer = transform.StackPointer;
		var addressOperand = context.Operand1;
		var frameOperand = context.Operand2;
		var exceptionOperand = context.Operand3;

		context.SetInstruction(X86.Mov32, target, addressOperand);
		context.AppendInstruction(X86.Mov32, frame, frameOperand);
		context.AppendInstruction(X86.Mov32, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(X86.Sub32, stackPointer, stackPointer, Operand.CreateConstant32(4));
		context.AppendInstruction(X86.Mov32, transform.StackFrame, frame);
		context.AppendInstruction(X86.JmpExternal, null, target);

		TerminateBlock(context);
	}

	private static void TerminateBlock(Context context)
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
