// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::LocalHandlerJump")]
	private static void LocalHandlerJump(Context context, Transform transform)
	{
		var target = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);
		var frame = transform.PhysicalRegisters.Allocate64(CPURegister.RCX);
		var stackPointer = transform.StackPointer;
		var addressOperand = context.Operand1;
		var frameOperand = context.Operand2;
		var exceptionOperand = context.Operand3;

		context.SetInstruction(X64.Mov64, target, addressOperand);
		context.AppendInstruction(X64.Mov64, frame, frameOperand);
		context.AppendInstruction(X64.Mov64, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(X64.Sub64, stackPointer, stackPointer, Operand.CreateConstant64(8));
		context.AppendInstruction(X64.Mov64, transform.StackFrame, frame);
		context.AppendInstruction(X64.JmpExternal, null, target);

		TerminateBlock(context);
	}
}
