// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Intrinsics;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Runtime.Internal::RequiresAlignedMemoryAccess")]
	private static void RequiresAlignedMemoryAccess(Context context, Transform transform)
	{
		var value = transform.Architecture.PlatformName == "ARM32" ? Operand.Constant32_1 : Operand.Constant32_0;

		context.SetInstruction(IR.Move32, context.Result, value);
	}
}
