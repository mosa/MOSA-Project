// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM32.Transforms;
using Mosa.Compiler.ARM32.Transforms.Stack;
using Mosa.Runtime;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::ResumeExceptionFunclet")]
	private static void ResumeExceptionFunclet(Context context, Transform transform)
	{
		var contextOperand = context.Operand1;
		var statusOperand = context.Operand2;
		var contextPointer = transform.PhysicalRegisters.Allocate32(CPURegister.R2);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		var status = BaseARM32Transform.MoveConstantToRegister(transform, context, statusOperand);

		context.SetInstruction(ARM32.Mov, contextPointer, contextOperand);
		Store(context, transform, contextPointer, ExceptionDispatchLayout.CompletionStatusOffset(4), status);
		context.AppendInstruction(ARM32.Mov, result, Operand.Constant32_0);
		ExceptionFuncletReturn.Restore(context, transform, contextPointer);
		context.AppendInstruction(ARM32.Bx, null, transform.LinkRegister);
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
