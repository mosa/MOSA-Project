// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Shrx32")]
	private static void Shrx32(Context context, Transform transform)
	{
		context.SetInstruction(!CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X86.Shr32 : X86.Shrx32, context.Result, context.Operand1, context.Operand2);
	}
}
