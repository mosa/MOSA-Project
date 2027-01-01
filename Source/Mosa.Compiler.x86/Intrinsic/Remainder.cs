// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Remainder")]
	private static void Remainder(Context context, Transform transform)
	{
		var result = context.Result;
		var dividend = context.Operand1;
		var divisor = context.Operand2;

		if (result.IsR8)
		{
			var xmm1 = transform.VirtualRegisters.AllocateR8();
			var xmm2 = transform.VirtualRegisters.AllocateR8();
			var xmm3 = transform.VirtualRegisters.AllocateR8();

			context.SetInstruction(X86.Divsd, xmm1, dividend, divisor);
			if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Sse41))
				context.AppendInstruction(X86.Roundsd, xmm2, xmm1, Operand.Constant32_3);
			else
				RoundFallback(context, transform, xmm2, xmm1, true, 0, true);
			context.AppendInstruction(X86.Mulsd, xmm3, divisor, xmm2);
			context.AppendInstruction(X86.Subsd, result, dividend, xmm3);
		}
		else
		{
			var xmm1 = transform.VirtualRegisters.AllocateR4();
			var xmm2 = transform.VirtualRegisters.AllocateR4();
			var xmm3 = transform.VirtualRegisters.AllocateR4();

			context.SetInstruction(X86.Divss, xmm1, dividend, divisor);
			if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Sse41))
				context.AppendInstruction(X86.Roundss, xmm2, xmm1, Operand.Constant32_3);
			else
				RoundFallback(context, transform, xmm2, xmm1, false, 0, true);
			context.AppendInstruction(X86.Mulss, xmm3, divisor, xmm2);
			context.AppendInstruction(X86.Subss, result, dividend, xmm3);
		}
	}
}
