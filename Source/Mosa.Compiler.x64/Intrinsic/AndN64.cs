// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::AndN64")]
	private static void AndN64(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi1))
		{
			context.SetInstruction(X64.AndN64, context.Result, context.Operand1, context.Operand2);
			return;
		}

		var result = context.Result;
		var left = context.Operand1;
		var right = context.Operand2;
		var inverted = transform.VirtualRegisters.Allocate64();
		context.SetInstruction(IR.Not64, inverted, left);
		context.AppendInstruction(IR.And64, result, inverted, right);
	}
}
