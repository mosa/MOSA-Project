// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms;
using Mosa.Runtime.RISCV64;

namespace Mosa.Compiler.RISCV64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::Nop")]
	private static void Nop(Context context, Transform transform)
	{
		context.SetInstruction(RISCV64.Nop);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::Ebreak")]
	private static void Ebreak(Context context, Transform transform)
	{
		context.SetInstruction(RISCV64.Ebreak);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::FatalBreak")]
	private static void FatalBreak(Context context, Transform transform)
	{
		var value = BaseRISCV64Transform.MoveConstantToRegister(transform, context, Operand.CreateConstant64(uint.MaxValue));
		var destination = transform.PhysicalRegisters.Allocate64(CPURegister.A0);
		context.InsertBefore().SetInstruction(RISCV64.Addi, destination, value, Operand.Constant64_0);
		context.SetInstruction(RISCV64.Ebreak);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::Sret")]
	private static void Sret(Context context, Transform transform) => context.SetInstruction(RISCV64.Sret);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::Wfi")]
	private static void Wfi(Context context, Transform transform) => context.SetInstruction(RISCV64.Wfi);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::GetInitialHeap")]
	private static void GetInitialHeap(Context context, Transform transform)
	{
		context.SetInstruction(RISCV64.LoadAddress, context.Result,
			Operand.CreateLabel(InitialLayout.HeapSymbol, false));
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::GetBootInfo")]
	private static void GetBootInfo(Context context, Transform transform)
	{
		context.SetInstruction(RISCV64.LoadAddress, context.Result,
			Operand.CreateLabel(InitialLayout.BootInfoSymbol, false));
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::FSqrt32")]
	private static void FSqrt32(Context context, Transform transform) => FSqrt(context, transform, RISCV64.FsqrtS);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::FSqrt64")]
	private static void FSqrt64(Context context, Transform transform) => FSqrt(context, transform, RISCV64.FsqrtD);

	private static void FSqrt(Context context, Transform transform, BaseInstruction instruction)
	{
		var value = Transforms.BaseIR.FloatingPointBinaryTransform.MoveConstantToFloatRegister(context, transform, context.Operand1);
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		context.SetInstruction(instruction, context.Result, value, zero);
	}

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrw")]
	private static void ReadCsrrw(Context context, Transform transform) => ReadCsr(context);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrs")]
	private static void ReadCsrrs(Context context, Transform transform) => ReadCsr(context);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::ReadCsrrc")]
	private static void ReadCsrrc(Context context, Transform transform) => ReadCsr(context);

	private static void ReadCsr(Context context, BaseInstruction instruction = null)
	{
		var address = CsrAddress(context);
		var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);
		// csrrs with rs1=zero reads the CSR without modifying it. csrrw would
		// write zero and could clear interrupt, FPU, or exception state.
		context.SetInstruction(instruction ?? RISCV64.Csrrs, context.Result, zero, address);
	}

	private static Operand CsrAddress(Context context)
	{
		var address = context.Operand1;
		var visited = new HashSet<Operand>();
		while (!address.IsResolvedConstant && address.IsVirtualRegister && address.IsDefinedOnce && visited.Add(address))
		{
			var definition = address.Definitions[0];
			if (!IsConstantPreservingMove(definition.Instruction))
				break;
			var source = definition.Operand1;
			if (source.IsResolvedConstant && definition.Instruction == IR.SignExtend32x64)
				address = Operand.CreateConstant64((ulong)(long)(int)source.ConstantUnsigned64);
			else if (source.IsResolvedConstant && definition.Instruction == IR.ZeroExtend32x64)
				address = Operand.CreateConstant64((uint)source.ConstantUnsigned64);
			else
				address = source;
		}
		if (!address.IsResolvedConstant || address.ConstantUnsigned64 > 0xFFF)
			throw new CompilerException($"RISC-V CSR address must be a resolved unsigned 12-bit constant: {context}");
		return address;
	}

	private static bool IsConstantPreservingMove(BaseInstruction instruction)
	{
		return instruction == IR.Move32 || instruction == IR.Move64
			|| instruction == IR.SignExtend32x64 || instruction == IR.ZeroExtend32x64;
	}
}
