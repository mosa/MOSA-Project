// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::FrameJump")]
	private static void FrameJump(Context context, Transform transform)
	{
		var target = transform.PhysicalRegisters.Allocate64(CPURegister.R0);
		var stack = transform.PhysicalRegisters.Allocate64(CPURegister.R1);
		var frame = transform.PhysicalRegisters.Allocate64(CPURegister.R2);
		var addressOperand = context.Operand1;
		var stackOperand = context.Operand2;
		var frameOperand = context.Operand3;
		var exceptionOperand = context.Operand4;

		context.SetInstruction(ARM64.Mov64, target, addressOperand);
		context.AppendInstruction(ARM64.Mov64, stack, stackOperand);
		context.AppendInstruction(ARM64.Mov64, frame, frameOperand);
		context.AppendInstruction(ARM64.Mov64, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(ARM64.Mov64, transform.StackFrame, frame);
		context.AppendInstruction(ARM64.Add64, transform.StackPointer, stack, Operand.Constant64_0);
		context.AppendInstruction(ARM64.Br, null, target);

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
