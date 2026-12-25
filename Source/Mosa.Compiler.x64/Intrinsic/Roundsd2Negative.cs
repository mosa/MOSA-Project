// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Roundsd2Negative")]
	private static void Roundsd2Negative(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Sse41))
			context.SetInstruction(X64.Roundsd, context.Result, context.Operand1, Operand.Constant64_1);
		else
			RoundFallback(context, transform, context.Result, context.Operand1, true, -1, false);
	}
}
