// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Blsr64")]
	private static void Blsr64(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi1))
		{
			context.SetInstruction(X64.Blsr64, context.Result, context.Operand1);
			return;
		}

		var result = context.Result;
		var value = context.Operand1;
		var previous = transform.VirtualRegisters.Allocate64();
		context.SetInstruction(IR.Sub64, previous, value, Operand.Constant64_1);
		context.AppendInstruction(IR.And64, result, value, previous);
	}
}
