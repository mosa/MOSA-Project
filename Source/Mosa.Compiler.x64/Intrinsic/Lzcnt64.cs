// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Lzcnt64")]
	private static void Lzcnt64(Context context, Transform transform)
	{
		context.SetInstruction(X64.Lzcnt64, context.Result, context.Operand1);
	}
}
