// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Shlx32")]
	private static void Shlx32(Context context, Transform transform)
	{
		context.SetInstruction(!CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X86.Shl32 : X86.Shlx32, context.Result, context.Operand1, context.Operand2);
	}
}
