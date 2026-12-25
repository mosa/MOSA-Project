// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Sarx32")]
	private static void Sarx32(Context context, Transform transform)
	{
		context.SetInstruction(!CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X64.Sar32 : X64.Sarx32, context.Result, context.Operand1, context.Operand2);
	}
}
