// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Shrx64")]
	private static void Shrx64(Context context, Transform transform)
	{
		context.SetInstruction(!CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X64.Shr64 : X64.Shrx64, context.Result, context.Operand1, context.Operand2);
	}
}
