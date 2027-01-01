// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Tzcnt64")]
	private static void Tzcnt64(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi1))
			context.SetInstruction(X64.Tzcnt64, context.Result, context.Operand1);
		else
			BitCountFallback(context, transform, true, BitCountKind.Tzcnt);
	}
}
