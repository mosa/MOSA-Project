// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms;

namespace Mosa.Compiler.RISCV64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange32")]
	private static void AtomicCompareExchange32(Context context, Transform transform) => CompareExchange(context, transform, false);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::AtomicCompareExchange64")]
	private static void AtomicCompareExchange64(Context context, Transform transform) => CompareExchange(context, transform, true);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::Fence")]
	private static void Fence(Context context, Transform transform)
	{
		context.SetInstruction(RISCV64.Fence);
	}

	private static void CompareExchange(Context context, Transform transform, bool is64Bit)
	{
		var result = context.Result;
		var address = PreserveScratch(transform, context, BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1));
		var value = PreserveScratch(transform, context, BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand2));
		var comparand = PreserveScratch(transform, context, BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand3));
		if (!is64Bit)
		{
			var extendedValue = transform.VirtualRegisters.Allocate64();
			var extendedComparand = transform.VirtualRegisters.Allocate64();
			var insertion = context.InsertBefore();
			insertion.SetInstruction(RISCV64.Addiw, extendedValue, value, Operand.Constant64_0);
			insertion.AppendInstruction(RISCV64.Addiw, extendedComparand, comparand, Operand.Constant64_0);
			value = extendedValue;
			comparand = extendedComparand;
		}
		var oldValue = is64Bit ? transform.VirtualRegisters.Allocate64() : transform.VirtualRegisters.Allocate32();
		// T0 is reserved throughout this sequence. A virtual status could alias
		// an input on the retry edge and destroy the address or comparand.
		var status = transform.PhysicalRegisters.Allocate32(CPURegister.T0);
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);
		var load = is64Bit ? RISCV64.LrD : RISCV64.LrW;
		var store = is64Bit ? RISCV64.ScD : RISCV64.ScW;
		var next = transform.Split(context);
		var blocks = transform.CreateNewBlockContexts(3, context.Label);
		var retry = blocks[0];
		var storeFailed = blocks[1];
		var mismatch = blocks[2];

		context.SetInstruction(RISCV64.J, retry.Block);
		retry.AppendInstruction(RISCV64.Fence);
		retry.AppendInstruction(load, oldValue, address, zero);
		retry.AppendInstruction(RISCV64.Bne, null, oldValue, comparand, (Operand)null);
		retry.AddBranchTarget(mismatch.Block);
		retry.AppendInstruction(store, status, address, value);
		retry.AppendInstruction(RISCV64.Bne, null, status, zero, (Operand)null);
		retry.AddBranchTarget(storeFailed.Block);
		retry.AppendInstruction(RISCV64.Fence);
		MoveResult(retry, result, oldValue, is64Bit);
		retry.AppendInstruction(RISCV64.J, next.Block);

		// A failed SC clears the reservation. Retry with a fresh full fence.
		storeFailed.AppendInstruction(RISCV64.J, retry.Block);

		// An SC of the old value clears a mismatching reservation without changing
		// the location when the reservation is still valid. If another hart wrote
		// the location, the SC fails and no store occurs.
		mismatch.AppendInstruction(store, status, address, oldValue);
		mismatch.AppendInstruction(RISCV64.Fence);
		MoveResult(mismatch, result, oldValue, is64Bit);
		mismatch.AppendInstruction(RISCV64.J, next.Block);
	}

	private static Operand PreserveScratch(Transform transform, Context context, Operand operand)
	{
		if (!operand.IsPhysicalRegister || operand.Register != CPURegister.T0)
			return operand;

		var copy = transform.VirtualRegisters.Allocate(operand);
		context.InsertBefore().SetInstruction(operand.IsInt32 ? RISCV64.Addiw : RISCV64.Addi,
			copy, operand, Operand.Constant64_0);
		return copy;
	}

	private static void MoveResult(Context context, Operand result, Operand oldValue, bool is64Bit)
	{
		if (result == null)
			return;
		context.AppendInstruction(is64Bit ? RISCV64.Addi : RISCV64.Addiw, result, oldValue, Operand.Constant64_0);
	}
}
