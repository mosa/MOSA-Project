// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::LocalHandlerJump")]
	private static void LocalHandlerJump(Context context, Transform transform)
	{
		var target = transform.PhysicalRegisters.Allocate64(CPURegister.R0);
		var frame = transform.PhysicalRegisters.Allocate64(CPURegister.R2);
		var stackPointer = transform.PhysicalRegisters.Allocate64(CPURegister.R3);
		var addressOperand = context.Operand1;
		var frameOperand = context.Operand2;
		var exceptionOperand = context.Operand3;

		context.SetInstruction(ARM64.Mov64, target, addressOperand);
		context.AppendInstruction(ARM64.Mov64, frame, frameOperand);
		context.AppendInstruction(ARM64.Mov64, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(ARM64.Add64, stackPointer, transform.StackPointer, Operand.Constant64_0);
		context.AppendInstruction(ARM64.Sub64, stackPointer, stackPointer, Operand.CreateConstant64(16));
		context.AppendInstruction(ARM64.Mov64, transform.StackFrame, frame);
		context.AppendInstruction(ARM64.Add64, transform.StackPointer, stackPointer, Operand.Constant64_0);
		context.AppendInstruction(ARM64.Br, null, target);

		TerminateBlock(context);
	}
}
