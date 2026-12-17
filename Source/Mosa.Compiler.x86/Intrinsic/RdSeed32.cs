// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::RdSeed32")]
	private static void RdSeed32(Context context, Transform transform)
	{
		var result = context.Result;
		var value = transform.VirtualRegisters.Allocate32();
		var success = transform.VirtualRegisters.Allocate32();
		var output = context.Operand1;

		context.SetInstruction(X86.Mov32, value, Operand.Constant32_0);
		context.AppendInstruction(X86.RdSeed32, value);
		context.AppendInstruction(X86.MovStore32, null, output, Operand.Constant32_0, value);
		context.AppendInstruction(X86.Setcc, ConditionCode.Carry, success);
		context.AppendInstruction(X86.Movzx8To32, result, success);
	}
}
