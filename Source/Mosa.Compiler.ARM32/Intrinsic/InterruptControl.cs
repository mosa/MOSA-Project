// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::ReadCPSR")]
	private static void ReadCPSR(Context context, Transform transform)
	{
		context.SetInstruction(ARM32.Mrs, context.Result, Operand.Constant32_0);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::WriteCPSR")]
	private static void WriteCPSR(Context context, Transform transform)
	{
		context.SetInstruction(ARM32.Msr, null, Operand.Constant32_0, Operand.CreateConstant32(1), context.Operand1);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::SetIRQStack")]
	private static void SetIRQStack(Context context, Transform transform)
	{
		var stackTop = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		var originalCpsr = transform.PhysicalRegisters.Allocate32(CPURegister.R1);
		var irqCpsr = transform.PhysicalRegisters.Allocate32(CPURegister.R2);
		var restoreCpsr = transform.PhysicalRegisters.Allocate32(CPURegister.R3);

		context.SetInstruction(ARM32.Mov, stackTop, context.Operand1);
		context.AppendInstruction(ARM32.Mrs, originalCpsr, Operand.Constant32_0);
		context.AppendInstruction(ARM32.Bic, irqCpsr, originalCpsr, Operand.CreateConstant32(0x1F));
		context.AppendInstruction(ARM32.Orr, irqCpsr, irqCpsr, Operand.CreateConstant32(0x92));
		context.AppendInstruction(ARM32.Orr, restoreCpsr, originalCpsr, Operand.CreateConstant32(0x80));
		context.AppendInstruction(ARM32.Msr, null, Operand.Constant32_0, Operand.Constant32_1, irqCpsr);
		context.AppendInstruction(ARM32.Mov, transform.PhysicalRegisters.Allocate32(CPURegister.SP), stackTop);
		context.AppendInstruction(ARM32.Msr, null, Operand.Constant32_0, Operand.Constant32_1, restoreCpsr);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::WriteVectorBase")]
	private static void WriteVectorBase(Context context, Transform transform)
	{
		WriteSystemControlRegister(context, transform, 12, 0, 0);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::CleanDataCacheLine")]
	private static void CleanDataCacheLine(Context context, Transform transform)
	{
		WriteSystemControlRegister(context, transform, 7, 10, 1);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::InvalidateDataCacheLine")]
	private static void InvalidateDataCacheLine(Context context, Transform transform)
	{
		WriteSystemControlRegister(context, transform, 7, 6, 1);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::InvalidateInstructionCache")]
	private static void InvalidateInstructionCache(Context context, Transform transform)
	{
		var register = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		context.SetInstruction(ARM32.Mov, register, Operand.Constant32_0);
		context.AppendInstruction(ARM32.Mcr, register, Operand.CreateConstant32(15), Operand.Constant32_0,
			new List<Operand> { Operand.CreateConstant32(7), Operand.CreateConstant32(5), Operand.Constant32_0 });
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::DataSyncBarrier")]
	private static void DataSyncBarrier(Context context, Transform transform)
	{
		context.SetInstruction(ARM32.Dsb);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::Sev")]
	private static void SendEvent(Context context, Transform transform)
	{
		context.SetInstruction(ARM32.Sev);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::InstructionSyncBarrier")]
	private static void InstructionSyncBarrier(Context context, Transform transform)
	{
		context.SetInstruction(ARM32.Isb);
	}

	private static void WriteSystemControlRegister(Context context, Transform transform, uint cRegister, uint cRegister2, uint opcode2)
	{
		var register = transform.PhysicalRegisters.Allocate32(CPURegister.R0);
		context.SetInstruction(ARM32.Mov, register, context.Operand1);
		context.AppendInstruction(ARM32.Mcr, register, Operand.CreateConstant32(15), Operand.Constant32_0,
			new List<Operand> { Operand.CreateConstant32(cRegister), Operand.CreateConstant32(cRegister2), Operand.CreateConstant32(opcode2) });
	}
}
