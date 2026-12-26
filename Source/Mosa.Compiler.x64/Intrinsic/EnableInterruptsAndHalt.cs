// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::EnableInterruptsAndHalt")]
	private static void EnableInterruptsAndHalt(Context context, Transform transform)
	{
		context.SetInstruction(X64.Sti);
		context.AppendInstruction(X64.Hlt);
	}
}
