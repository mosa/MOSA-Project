// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64.CompilerStages;
using Mosa.Compiler.ARM64.Instructions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::InstallVectors")]
	private static void InstallVectors(Context context, Transform transform)
	{
		var address = transform.PhysicalRegisters.Allocate64(CPURegister.R16);
		var vectorTable = Operand.CreateLabel(ExceptionVectorTable.SymbolName, false);
		context.SetInstruction(ARM64.Movw64, address, vectorTable);
		context.AppendInstruction(ARM64.Movt64, address, address, vectorTable);
		context.AppendInstruction(ARM64.Movt64Lsl32, address, address, vectorTable);
		context.AppendInstruction(ARM64.Movt64Lsl48, address, address, vectorTable);
		WriteVectorBase(context, address);
	}

	internal static void WriteVectorBase(Context context, Operand address)
	{
		context.AppendInstruction(ARM64.Dsb);
		context.AppendInstruction(ARM64.MsrVbarEl1, null, address);
		context.AppendInstruction(ARM64.Isb);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::MrsMpidrEl1")]
	private static void MrsMpidrEl1(Context context, Transform transform) => context.SetInstruction(ARM64.MrsMpidrEl1, context.Result);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::ReadCurrentEl")]
	private static void ReadCurrentEl(Context context, Transform transform) => context.SetInstruction(ARM64.MrsCurrentEl, context.Result);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::ReadSpSel")]
	private static void ReadSpSel(Context context, Transform transform) => context.SetInstruction(ARM64.MrsSpSel, context.Result);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::UseCurrentStackForExceptions")]
	private static void UseCurrentStackForExceptions(Context context, Transform transform)
	{
		var stack = transform.PhysicalRegisters.Allocate64(CPURegister.SP);
		var scratch = transform.PhysicalRegisters.Allocate64(CPURegister.R16);

		context.SetInstruction(ARM64.Add64, scratch, stack, Operand.Constant64_0);
		context.AppendInstruction(ARM64.SelectSpEl1);
		context.AppendInstruction(ARM64.Add64, stack, scratch, Operand.Constant64_0);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::ReadCounterFrequency")]
	private static void ReadCounterFrequency(Context context, Transform transform) => context.SetInstruction(ARM64.MrsCntfrqEl0, context.Result);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::ReadInterruptAcknowledge")]
	private static void ReadInterruptAcknowledge(Context context, Transform transform) => context.SetInstruction(ARM64.MrsIccIar1El1, context.Result);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::MsrIccEoir1El1")]
	private static void MsrIccEoir1El1(Context context, Transform transform) => WriteSystemRegister(context, ARM64.MsrIccEoir1El1, transform);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::ReadDaif")]
	private static void ReadDaif(Context context, Transform transform) => context.SetInstruction(ARM64.MrsDaif, context.Result);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::WriteDaif")]
	private static void WriteDaif(Context context, Transform transform) => WriteSystemRegister(context, ARM64.MsrDaif, transform);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::SetPhysicalTimerValue")]
	private static void SetPhysicalTimerValue(Context context, Transform transform) => WriteSystemRegister(context, ARM64.MsrCntpTvalEl0, transform);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::SetPhysicalTimerControl")]
	private static void SetPhysicalTimerControl(Context context, Transform transform) => WriteSystemRegister(context, ARM64.MsrCntpCtlEl0, transform);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::ConfigureGicCpuInterface")]
	private static void ConfigureGicCpuInterface(Context context, Transform transform)
	{
		var value = transform.VirtualRegisters.Allocate64();
		context.SetInstruction(ARM64.Movw64, value, Operand.CreateConstant32(1));
		context.AppendInstruction(ARM64.MsrIccSreEl1, null, value);
		context.AppendInstruction(ARM64.Isb);
		context.AppendInstruction(ARM64.Movw64, value, Operand.CreateConstant32(0xFF));
		context.AppendInstruction(ARM64.MsrIccPmrEl1, null, value);
		context.AppendInstruction(ARM64.Movw64, value, Operand.CreateConstant32(1));
		context.AppendInstruction(ARM64.MsrIccIgrpen1El1, null, value);
		context.AppendInstruction(ARM64.Isb);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::Dsb")]
	private static void Dsb(Context context, Transform transform) => context.SetInstruction(ARM64.Dsb);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::Sev")]
	private static void Sev(Context context, Transform transform) => context.SetInstruction(ARM64.Sev);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::EnableInterrupts")]
	private static void EnableInterrupts(Context context, Transform transform) => context.SetInstruction(ARM64.DaifClr);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::DisableInterrupts")]
	private static void DisableInterrupts(Context context, Transform transform) => context.SetInstruction(ARM64.DaifSet);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::Wfi")]
	private static void Wfi(Context context, Transform transform) => context.SetInstruction(ARM64.Wfi);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::SwitchContext")]
	private static void SwitchContext(Context context, Transform transform)
	{
		var stackPointer = transform.PhysicalRegisters.Allocate64(CPURegister.SP);
		var scratch = transform.PhysicalRegisters.Allocate64(CPURegister.R16);

		context.SetInstruction(ARM64.Add64, stackPointer, context.Operand1, Operand.Constant64_0);
		context.AppendInstruction(ARM64.Ldr64, scratch, stackPointer, Operand.CreateConstant64(0x118));
		context.AppendInstruction(ARM64.MsrElrEl1, null, scratch);
		context.AppendInstruction(ARM64.Ldr64, scratch, stackPointer, Operand.CreateConstant64(0x120));
		context.AppendInstruction(ARM64.MsrSpsrEl1, null, scratch);

		for (var register = 0; register < 16; register += 2)
			AppendRestoreRegisterPair(context, transform, stackPointer, register, register + 1, register * 8);

		for (var register = 18; register <= 28; register += 2)
			AppendRestoreRegisterPair(context, transform, stackPointer, register, register + 1, 144 + (register - 18) * 8);

		var linkRegister = transform.PhysicalRegisters.Allocate64(CPURegister.LR);
		context.AppendInstruction(ARM64.Ldr64, linkRegister, stackPointer, Operand.CreateConstant64(0xF0));
		context.AppendInstruction(ARM64.Add64, stackPointer, stackPointer, Operand.CreateConstant64(0x130));

		var register16 = transform.PhysicalRegisters.Allocate64(CPURegister.R16);
		var register17 = transform.PhysicalRegisters.Allocate64(CPURegister.R17);
		context.AppendInstruction2(ARM64.Ldp64, register16, register17, stackPointer, Operand.Constant64_0);
		context.AppendInstruction(ARM64.Add64, stackPointer, stackPointer, Operand.CreateConstant64(16));
		context.AppendInstruction(ARM64.Eret);
	}

	private static void AppendRestoreRegisterPair(Context context, Transform transform, Operand stackPointer, int first, int second, int offset)
	{
		var result = transform.PhysicalRegisters.Allocate64(GetRegister(first));
		var result2 = transform.PhysicalRegisters.Allocate64(GetRegister(second));
		context.AppendInstruction2(ARM64.Ldp64, result, result2, stackPointer, Operand.CreateConstant64(offset));
	}

	private static PhysicalRegister GetRegister(int register) => register switch
	{
		0 => CPURegister.R0,
		1 => CPURegister.R1,
		2 => CPURegister.R2,
		3 => CPURegister.R3,
		4 => CPURegister.R4,
		5 => CPURegister.R5,
		6 => CPURegister.R6,
		7 => CPURegister.R7,
		8 => CPURegister.R8,
		9 => CPURegister.R9,
		10 => CPURegister.R10,
		11 => CPURegister.R11,
		12 => CPURegister.R12,
		13 => CPURegister.R13,
		14 => CPURegister.R14,
		15 => CPURegister.R15,
		18 => CPURegister.R18,
		19 => CPURegister.R19,
		20 => CPURegister.R20,
		21 => CPURegister.R21,
		22 => CPURegister.R22,
		23 => CPURegister.R23,
		24 => CPURegister.R24,
		25 => CPURegister.R25,
		26 => CPURegister.R26,
		27 => CPURegister.R27,
		28 => CPURegister.R28,
		29 => CPURegister.FP,
		_ => throw new ArgumentOutOfRangeException(nameof(register))
	};

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerStart")]
	private static void TriggerSchedulerStart(Context context, Transform transform) => context.SetInstruction(ARM64.Svc, null, Operand.CreateConstant32(0));

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerYield")]
	private static void TriggerSchedulerYield(Context context, Transform transform) => context.SetInstruction(ARM64.Svc, null, Operand.CreateConstant32(1));

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::TriggerThreadTermination")]
	private static void TriggerThreadTermination(Context context, Transform transform) => context.SetInstruction(ARM64.Svc, null, Operand.CreateConstant32(2));

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::TriggerSchedulerSystemCall")]
	private static void TriggerSchedulerSystemCall(Context context, Transform transform) => context.SetInstruction(ARM64.Svc, null, Operand.CreateConstant32(3));

	private static void WriteSystemRegister(Context context, BaseInstruction instruction, Transform transform)
	{
		var value = transform.VirtualRegisters.Allocate64();
		context.InsertBefore().SetInstruction(ARM64.Mov64, value, context.Operand1);
		context.SetInstruction(instruction, null, value);
	}
}
