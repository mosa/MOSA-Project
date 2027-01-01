// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.CompilerStages;
using Mosa.Compiler.RISCV64.Transforms;
using Mosa.Runtime.RISCV64;

namespace Mosa.Compiler.RISCV64.Intrinsic;

internal static partial class IntrinsicMethods
{
	private const ulong Sstatus = 0x100;
	private const ulong Sie = 0x104;
	private const ulong Sscratch = 0x140;
	private const ulong Stvec = 0x105;
	private const ulong SupervisorSoftwareInterrupt = 1UL << 1;
	private const ulong SupervisorTimerInterrupt = 1UL << 5;
	private const ulong SupervisorExternalInterrupt = 1UL << 9;
	private const ulong SupervisorInterruptEnable = 1UL << 1;

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::InstallTrapEntry")]
	private static void InstallTrapEntry(Context context, Transform transform)
	{
		var address = transform.VirtualRegisters.Allocate64();
		var initialStack = transform.VirtualRegisters.Allocate64();
		var threadPointer = transform.PhysicalRegisters.Allocate64(CPURegister.TP);
		var idleToken = transform.VirtualRegisters.Allocate64();
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		var entry = Operand.CreateLabel(RISCV64TrapEntry.SymbolName, false);
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.LoadAddress, initialStack, Operand.CreateLabel(InitialLayout.BootInfoSymbol, false));
		insertion.AppendInstruction(RISCV64.Ld, threadPointer, initialStack, Operand.CreateConstant64(24));
		insertion.AppendInstruction(RISCV64.Addi, idleToken, zero, Operand.Constant64_1);
		insertion.AppendInstruction(RISCV64.Csrrw, zero, idleToken, Operand.CreateConstant64(Sscratch));
		insertion.AppendInstruction(RISCV64.LoadAddress, address, entry);
		insertion.AppendInstruction(RISCV64.Csrrw, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), address, Operand.CreateConstant64(Stvec));
		context.Empty();
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::EnableInterrupts")]
	private static void EnableInterrupts(Context context, Transform transform) => SetInterruptMask(context, transform, true);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::DisableInterrupts")]
	private static void DisableInterrupts(Context context, Transform transform) => SetInterruptMask(context, transform, false);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SaveAndDisableInterrupts")]
	private static void SaveAndDisableInterrupts(Context context, Transform transform)
	{
		var status = transform.VirtualRegisters.Allocate64();
		var mask = transform.VirtualRegisters.Allocate64();
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Csrrs, status, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), Operand.CreateConstant64(Sstatus));
		insertion.AppendInstruction(RISCV64.Andi, context.Result, status, Operand.CreateConstant64(SupervisorInterruptEnable));
		insertion.AppendInstruction(RISCV64.Addi, mask, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), Operand.CreateConstant64(SupervisorInterruptEnable));
		insertion.AppendInstruction(RISCV64.Csrrc, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), mask, Operand.CreateConstant64(Sstatus));
		context.Empty();
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::RestoreInterrupts")]
	private static void RestoreInterrupts(Context context, Transform transform)
	{
		var state = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1);
		var mask = transform.VirtualRegisters.Allocate64();
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Addi, mask, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), Operand.CreateConstant64(SupervisorInterruptEnable));
		insertion.AppendInstruction(RISCV64.Csrrc, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), mask, Operand.CreateConstant64(Sstatus));
		insertion.AppendInstruction(RISCV64.Csrrs, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), state, Operand.CreateConstant64(Sstatus));
		context.Empty();
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SetInterruptSources")]
	private static void SetInterruptSources(Context context, Transform transform)
	{
		var sources = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1);
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Csrrw, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), sources, Operand.CreateConstant64(Sie));
		context.Empty();
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SetTimerInterrupt")]
	private static void SetTimerInterrupt(Context context, Transform transform) => SetSourceInterrupt(context, transform, SupervisorTimerInterrupt);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SetExternalInterrupt")]
	private static void SetExternalInterrupt(Context context, Transform transform) => SetSourceInterrupt(context, transform, SupervisorExternalInterrupt);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SetSoftwareInterrupt")]
	private static void SetSoftwareInterrupt(Context context, Transform transform) => SetSourceInterrupt(context, transform, SupervisorSoftwareInterrupt);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SetTimer")]
	private static void SetTimer(Context context, Transform transform)
	{
		var deadline = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1);
		var a0 = transform.PhysicalRegisters.Allocate64(CPURegister.A0);
		var a7 = transform.PhysicalRegisters.Allocate64(CPURegister.A7);
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Addi, a0, deadline, Operand.Constant64_0);
		insertion.AppendInstruction(RISCV64.Addi, a7, zero, Operand.Constant64_0);
		insertion.AppendInstruction(RISCV64.Ecall);
		context.Empty();
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SetTrapStackTop")]
	private static void SetTrapStackTop(Context context, Transform transform)
	{
		var stackTop = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1);
		var threadPointer = transform.PhysicalRegisters.Allocate64(CPURegister.TP);
		context.SetInstruction(RISCV64.Addi, threadPointer, stackTop, Operand.Constant64_0);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::SwitchContext")]
	private static void SwitchContext(Context context, Transform transform)
	{
		var frame = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1);
		var restoreFrame = transform.PhysicalRegisters.Allocate64(CPURegister.T0);
		var target = transform.PhysicalRegisters.Allocate64(CPURegister.T1);
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		context.Empty();
		new Architecture().InsertMoveInstruction(context, restoreFrame, frame);
		context.AppendInstruction(RISCV64.LoadAddress, target, Operand.CreateLabel(RISCV64TrapEntry.ContextRestoreSymbolName, false));
		context.AppendInstruction(RISCV64.Jalr, zero, target, Operand.Constant64_0);
		IntrinsicMethods.TerminateBlock(context);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::TriggerSchedulerStart")]
	private static void TriggerSchedulerStart(Context context, Transform transform) => TriggerSchedulerRequest(context, transform, 0);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::TriggerSchedulerYield")]
	private static void TriggerSchedulerYield(Context context, Transform transform) => TriggerSchedulerRequest(context, transform, 1);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::TriggerThreadTermination")]
	private static void TriggerThreadTermination(Context context, Transform transform) => TriggerSchedulerRequest(context, transform, 2);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::TriggerSchedulerSystemCall")]
	private static void TriggerSchedulerSystemCall(Context context, Transform transform) => TriggerSchedulerRequest(context, transform, 3);

	private static void TriggerSchedulerRequest(Context context, Transform transform, ulong request)
	{
		var value = transform.PhysicalRegisters.Allocate64(CPURegister.A0);
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Addi, value, zero, Operand.CreateConstant64(request));
		context.SetInstruction(RISCV64.Ebreak);
	}

	private static void SetInterruptMask(Context context, Transform transform, bool enable)
	{
		var mask = transform.VirtualRegisters.Allocate64();
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Addi, mask, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), Operand.CreateConstant64(SupervisorInterruptEnable));
		insertion.AppendInstruction(enable ? RISCV64.Csrrs : RISCV64.Csrrc, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), mask, Operand.CreateConstant64(Sstatus));
		context.Empty();
	}

	private static void SetSourceInterrupt(Context context, Transform transform, ulong maskValue)
	{
		var enabled = context.Operand1;
		var mask = transform.VirtualRegisters.Allocate64();
		var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);
		if (enabled.IsResolvedConstant)
		{
			var constantInsertion = context.InsertBefore();
			constantInsertion.SetInstruction(RISCV64.Addi, mask, zero, Operand.CreateConstant64(maskValue));
			constantInsertion.AppendInstruction(enabled.ConstantUnsigned64 != 0 ? RISCV64.Csrrs : RISCV64.Csrrc, zero, mask, Operand.CreateConstant64(Sie));
			context.Empty();
			return;
		}

		enabled = BaseRISCV64Transform.MoveConstantToRegister(transform, context, enabled);
		var next = transform.Split(context);
		var blocks = transform.CreateNewBlockContexts(2, context.Label);
		var enable = blocks[0];
		var disable = blocks[1];
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Addi, mask, zero, Operand.CreateConstant64(maskValue));
		context.SetInstruction(RISCV64.Bne, null, enabled, zero, null);
		context.AddBranchTarget(enable.Block);
		context.AppendInstruction(RISCV64.J, disable.Block);
		enable.AppendInstruction(RISCV64.Csrrs, zero, mask, Operand.CreateConstant64(Sie));
		enable.AppendInstruction(RISCV64.J, next.Block);
		disable.AppendInstruction(RISCV64.Csrrc, zero, mask, Operand.CreateConstant64(Sie));
		disable.AppendInstruction(RISCV64.J, next.Block);
	}
}
