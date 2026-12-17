// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::AndN32")]
	private static void AndN32(Context context, Transform transform)
	{
		context.SetInstruction(X64.AndN32, context.Result, context.Operand1, context.Operand2);
	}
}
