// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM32.Transforms;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::LocalHandlerJump")]
	private static void LocalHandlerJump(Context context, Transform transform)
	{
		var target = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		var frame = transform.PhysicalRegisters.Allocate32(CPURegister.R2);
		var stackPointer = transform.StackPointer;
		var addressOperand = context.Operand1;
		var frameOperand = context.Operand2;
		var exceptionOperand = context.Operand3;

		context.SetInstruction(ARM32.Mov, target, addressOperand);
		context.AppendInstruction(ARM32.Mov, frame, frameOperand);
		context.AppendInstruction(ARM32.Mov, transform.ExceptionRegister, exceptionOperand);
		context.AppendInstruction(ARM32.Sub, stackPointer, stackPointer, Operand.CreateConstant32(4));
		context.AppendInstruction(ARM32.Mov, transform.StackFrame, frame);
		context.AppendInstruction(BranchRegister.Instance, null, target);

		TerminateBlock(context);
	}
}
