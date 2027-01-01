// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Popcnt64")]
	private static void Popcnt64(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Popcnt))
			context.SetInstruction(X64.Popcnt64, context.Result, context.Operand1);
		else
			BitCountFallback(context, transform, true, BitCountKind.Popcnt);
	}
}
