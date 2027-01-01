// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::FrameJump")]
	private static void FrameJump(Context context, Transform transform)
	{
		var target = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		var stack = transform.PhysicalRegisters.Allocate32(CPURegister.R1);
		var frame = transform.PhysicalRegisters.Allocate32(CPURegister.R2);

		var addressOperand = context.Operand1;
		var stackOperand = context.Operand2;
		var frameOperand = context.Operand3;
		var exceptionOperand = context.Operand4;

		context.SetInstruction(ARM32.Mov, target, addressOperand);
		context.AppendInstruction(ARM32.Mov, stack, stackOperand);
		context.AppendInstruction(ARM32.Mov, frame, frameOperand);
		context.AppendInstruction(ARM32.Mov, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(ARM32.Mov, transform.StackFrame, frame);
		context.AppendInstruction(ARM32.Mov, transform.StackPointer, stack);
		context.AppendInstruction(BranchRegister.Instance, null, target);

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
