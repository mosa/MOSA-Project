// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Lzcnt32")]
	private static void Lzcnt32(Context context, Transform transform)
	{
		context.SetInstruction(X64.Lzcnt32, context.Result, context.Operand1);
	}
}
