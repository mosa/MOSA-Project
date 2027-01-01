// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Blsr32")]
	private static void Blsr32(Context context, Transform transform)
	{
		if (CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi1))
		{
			context.SetInstruction(X86.Blsr32, context.Result, context.Operand1);
			return;
		}

		var result = context.Result;
		var value = context.Operand1;
		var copy = transform.VirtualRegisters.Allocate32();
		var decremented = transform.VirtualRegisters.Allocate32();
		context.SetInstruction(X86.Mov32, copy, value);
		context.AppendInstruction(X86.Sub32, decremented, copy, Operand.Constant32_1);
		context.AppendInstruction(X86.And32, result, copy, decremented);
	}
}
