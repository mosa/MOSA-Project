// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::AndN32")]
	private static void AndN32(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi1))
		{
			context.SetInstruction(X86.AndN32, context.Result, context.Operand1, context.Operand2);
			return;
		}

		var result = context.Result;
		var operand = context.Operand1;
		var value = context.Operand2;
		var copy = transform.VirtualRegisters.Allocate32();
		var inverted = transform.VirtualRegisters.Allocate32();
		context.SetInstruction(X86.Mov32, copy, operand);
		context.AppendInstruction(X86.Not32, inverted, copy);
		context.AppendInstruction(X86.And32, result, inverted, value);
	}
}
