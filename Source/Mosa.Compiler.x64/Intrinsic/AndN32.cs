// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::AndN32")]
	private static void AndN32(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi1))
		{
			context.SetInstruction(X64.AndN32, context.Result, context.Operand1, context.Operand2);
			return;
		}

		var result = context.Result;
		var left = context.Operand1;
		var right = context.Operand2;
		var inverted = transform.VirtualRegisters.Allocate32();
		context.SetInstruction(IR.Not32, inverted, left);
		context.AppendInstruction(IR.And32, result, inverted, right);
	}
}
