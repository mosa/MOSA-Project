// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms;

namespace Mosa.Compiler.RISCV64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::DeviceFence")]
	private static void DeviceFence(Context context, Transform transform) => context.SetInstruction(RISCV64.DeviceFence);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::MmioLoad8")]
	private static void MmioLoad8(Context context, Transform transform) => MmioLoad(context, transform, RISCV64.MmioLoad8, true);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::MmioLoad16")]
	private static void MmioLoad16(Context context, Transform transform) => MmioLoad(context, transform, RISCV64.MmioLoad16, true);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::MmioLoad32")]
	private static void MmioLoad32(Context context, Transform transform) => MmioLoad(context, transform, RISCV64.MmioLoad32, false);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::MmioStore8")]
	private static void MmioStore8(Context context, Transform transform) => MmioStore(context, transform, RISCV64.MmioStore8);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::MmioStore16")]
	private static void MmioStore16(Context context, Transform transform) => MmioStore(context, transform, RISCV64.MmioStore16);

	[IntrinsicMethod("Mosa.Compiler.RISCV64.Intrinsic::MmioStore32")]
	private static void MmioStore32(Context context, Transform transform) => MmioStore(context, transform, RISCV64.MmioStore32);

	private static void MmioLoad(Context context, Transform transform, BaseInstruction instruction, bool canonical32)
	{
		var address = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(instruction, context.Result, address, Operand.Constant64_0);
		if (canonical32)
			context.AppendInstruction(RISCV64.Addiw, context.Result, context.Result, Operand.Constant64_0);
	}

	private static void MmioStore(Context context, Transform transform, BaseInstruction instruction)
	{
		var address = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand1);
		var value = BaseRISCV64Transform.MoveConstantToRegister(transform, context, context.Operand2);
		context.SetInstruction(instruction, null, address, Operand.Constant64_0, value);
	}
}
