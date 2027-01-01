// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.RISCV64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::FrameJump")]
	private static void FrameJump(Context context, Transform transform)
	{
		var address = context.Operand1;
		var stack = context.Operand2;
		var frame = context.Operand3;
		var exception = context.Operand4;
		var target = transform.PhysicalRegisters.Allocate64(CPURegister.T0);
		var newStack = transform.PhysicalRegisters.Allocate64(CPURegister.T4);
		var newFrame = transform.PhysicalRegisters.Allocate64(CPURegister.T3);
		var exceptionRegister = transform.PhysicalRegisters.Allocate64(CPURegister.T1);

		context.Empty();
		MaterializePointer(context, target, address);
		MaterializePointer(context, newStack, stack);
		MaterializePointer(context, newFrame, frame);
		MaterializePointer(context, exceptionRegister, exception);
		context.AppendInstruction(RISCV64.Addi, transform.StackPointer, newStack, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Addi, transform.StackFrame, newFrame, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Jalr, transform.PhysicalRegisters.Allocate64(CPURegister.Zero), target, Operand.Constant64_0);
		TerminateBlock(context);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::LocalHandlerJump")]
	private static void LocalHandlerJump(Context context, Transform transform)
	{
		var address = context.Operand1;
		var frame = context.Operand2;
		var exception = context.Operand3;
		var target = transform.PhysicalRegisters.Allocate64(CPURegister.T0);
		var newFrame = transform.PhysicalRegisters.Allocate64(CPURegister.T4);
		var exceptionRegister = transform.PhysicalRegisters.Allocate64(CPURegister.T1);
		var stack = transform.PhysicalRegisters.Allocate64(CPURegister.T3);

		context.Empty();
		MaterializePointer(context, target, address);
		MaterializePointer(context, newFrame, frame);
		MaterializePointer(context, exceptionRegister, exception);
		context.AppendInstruction(RISCV64.Addi, stack, transform.StackPointer, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Addi, stack, stack, Operand.CreateConstant64(-16));
		context.AppendInstruction(RISCV64.Addi, transform.StackFrame, newFrame, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Addi, transform.StackPointer, stack, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Jalr, transform.PhysicalRegisters.Allocate64(CPURegister.Zero), target, Operand.Constant64_0);
		TerminateBlock(context);
	}

	private static void MaterializePointer(Context context, Operand destination, Operand value)
	{
		if (value.IsUnresolvedConstant)
		{
			context.AppendInstruction(RISCV64.LoadAddress, destination, value);
			return;
		}
		if (value.IsResolvedConstant)
		{
			new Architecture().InsertMoveInstruction(context, destination, value);
			return;
		}
		context.AppendInstruction(RISCV64.Addi, destination, value, Operand.Constant64_0);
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
