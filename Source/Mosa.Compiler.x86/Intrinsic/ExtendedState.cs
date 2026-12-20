// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Fxsave")]
	private static void Fxsave(Context context, Transform transform)
	{
		context.SetInstruction(X86.Fxsave, null, context.Operand1);
	}

	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Fxrstor")]
	private static void Fxrstor(Context context, Transform transform)
	{
		context.SetInstruction(X86.Fxrstor, null, context.Operand1);
	}
}
