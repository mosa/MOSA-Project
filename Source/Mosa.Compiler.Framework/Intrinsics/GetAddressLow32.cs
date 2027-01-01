// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Intrinsics;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Runtime.Internal::GetAddressLow32")]
	private static void GetAddressLow32(Context context, Transform transform)
	{
		context.SetInstruction(transform.Is32BitPlatform ? IR.Move32 : IR.Truncate64x32, context.Result, context.Operand1);
	}
}
