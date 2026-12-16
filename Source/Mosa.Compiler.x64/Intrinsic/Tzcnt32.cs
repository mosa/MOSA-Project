// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Tzcnt32")]
	private static void Tzcnt32(Context context, Transform transform)
	{
		context.SetInstruction(X64.Tzcnt32, context.Result, context.Operand1);
	}
}
