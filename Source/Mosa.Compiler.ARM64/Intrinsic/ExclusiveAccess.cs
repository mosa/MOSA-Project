// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM64.Transforms;

namespace Mosa.Compiler.ARM64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::AtomicCompareExchange32")]
	private static void AtomicCompareExchange32(Context context, Transform transform) => CompareExchange(context, transform, false);

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::AtomicCompareExchange64")]
	private static void AtomicCompareExchange64(Context context, Transform transform) => CompareExchange(context, transform, true);

	private static void CompareExchange(Context context, Transform transform, bool is64Bit)
	{
		var result = context.Result;
		var addressOperand = context.Operand1;
		var valueOperand = context.Operand2;
		var comparandOperand = context.Operand3;
		var oldValue = is64Bit ? transform.VirtualRegisters.Allocate64() : transform.VirtualRegisters.Allocate32();
		var status = transform.VirtualRegisters.Allocate32();
		var address = BaseARM32Transform.MoveConstantToRegister(transform, context, addressOperand);
		var value = BaseARM32Transform.MoveConstantToRegister(transform, context, valueOperand);
		var comparand = BaseARM32Transform.MoveConstantToRegister(transform, context, comparandOperand);
		var next = transform.Split(context);
		var blocks = transform.CreateNewBlockContexts(3, context.Label);
		var retry = blocks[0];
		var storeFailed = blocks[1];
		var mismatch = blocks[2];
		var load = is64Bit ? ARM64.Ldxr64 : ARM64.Ldxr32;
		var store = is64Bit ? ARM64.Stxr64 : ARM64.Stxr32;
		var compare = is64Bit ? ARM64.Cmp64 : ARM64.Cmp32;
		var compareStatus = ARM64.Cmp32;
		var move = is64Bit ? ARM64.Mov64 : ARM64.Mov32;

		context.SetInstruction(ARM64.B, retry.Block);

		retry.AppendInstruction(ARM64.Dmb);
		retry.AppendInstruction(load, oldValue, address);
		retry.AppendInstruction(compare, null, oldValue, comparand);
		retry.AppendInstruction(ARM64.BCond, ConditionCode.NotEqual, mismatch.Block);
		retry.AppendInstruction(store, status, address, value);
		retry.AppendInstruction(compareStatus, null, status, Operand.Constant32_0);
		retry.AppendInstruction(ARM64.BCond, ConditionCode.NotEqual, storeFailed.Block);
		retry.AppendInstruction(ARM64.Dmb);
		retry.AppendInstruction(move, result, oldValue);
		retry.AppendInstruction(ARM64.B, next.Block);

		storeFailed.AppendInstruction(ARM64.Clrex);
		storeFailed.AppendInstruction(ARM64.Yield);
		storeFailed.AppendInstruction(ARM64.B, retry.Block);

		mismatch.AppendInstruction(ARM64.Clrex);
		mismatch.AppendInstruction(ARM64.Dmb);
		mismatch.AppendInstruction(move, result, oldValue);
		mismatch.AppendInstruction(ARM64.B, next.Block);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::Dmb")]
	private static void Dmb(Context context, Transform transform)
	{
		context.SetInstruction(ARM64.Dmb);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::Yield")]
	private static void Yield(Context context, Transform transform)
	{
		context.SetInstruction(ARM64.Yield);
	}
}
