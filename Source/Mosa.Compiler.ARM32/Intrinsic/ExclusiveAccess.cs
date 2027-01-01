// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM32.Transforms;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::AtomicCompareExchange32")]
	private static void AtomicCompareExchange32(Context context, Transform transform)
	{
		var result = context.Result;
		var addressOperand = context.Operand1;
		var valueOperand = context.Operand2;
		var comparandOperand = context.Operand3;
		var oldValue = transform.VirtualRegisters.Allocate32();
		var status = transform.VirtualRegisters.Allocate32();
		var address = BaseARM32Transform.MoveConstantToRegister(transform, context, addressOperand);
		var value = BaseARM32Transform.MoveConstantToRegister(transform, context, valueOperand);
		var comparand = BaseARM32Transform.MoveConstantToRegister(transform, context, comparandOperand);
		var next = transform.Split(context);
		var blocks = transform.CreateNewBlockContexts(3, context.Label);
		var retry = blocks[0];
		var storeFailed = blocks[1];
		var mismatch = blocks[2];

		context.SetInstruction(ARM32.B, ConditionCode.Always, retry.Block);

		retry.AppendInstruction(ARM32.Dmb);
		retry.AppendInstruction(ARM32.Ldrex, ConditionCode.Always, oldValue, address);
		retry.AppendInstruction(ARM32.Cmp, ConditionCode.Always, null, oldValue, comparand);
		retry.AppendInstruction(ARM32.B, ConditionCode.NotEqual, mismatch.Block);
		retry.AppendInstruction(ARM32.Strex, ConditionCode.Always, status, address, value);
		retry.AppendInstruction(ARM32.Cmp, ConditionCode.Always, null, status, Operand.Constant32_0);
		retry.AppendInstruction(ARM32.B, ConditionCode.NotEqual, storeFailed.Block);
		retry.AppendInstruction(ARM32.Dmb);
		retry.AppendInstruction(ARM32.Mov, ConditionCode.Always, result, oldValue);
		retry.AppendInstruction(ARM32.B, ConditionCode.Always, next.Block);

		storeFailed.AppendInstruction(ARM32.Clrex);
		storeFailed.AppendInstruction(ARM32.Yield);
		storeFailed.AppendInstruction(ARM32.B, ConditionCode.Always, retry.Block);

		mismatch.AppendInstruction(ARM32.Clrex);
		mismatch.AppendInstruction(ARM32.Dmb);
		mismatch.AppendInstruction(ARM32.Mov, ConditionCode.Always, result, oldValue);
		mismatch.AppendInstruction(ARM32.B, ConditionCode.Always, next.Block);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::Dmb")]
	private static void Dmb(Context context, Transform transform)
	{
		context.SetInstruction(ARM32.Dmb);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::Yield")]
	private static void Yield(Context context, Transform transform)
	{
		context.SetInstruction(ARM32.Yield);
	}
}
