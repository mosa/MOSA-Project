// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Blsr32")]
	private static void Blsr32(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi1))
		{
			context.SetInstruction(X64.Blsr32, context.Result, context.Operand1);
			return;
		}

		var result = context.Result;
		var value = context.Operand1;
		var previous = transform.VirtualRegisters.Allocate32();
		context.SetInstruction(IR.Sub32, previous, value, Operand.Constant32_1);
		context.AppendInstruction(IR.And32, result, value, previous);
	}
}
