// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64.Transforms;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::SquareRoot32")]
	private static void SquareRoot32(Context context, Transform transform)
	{
		var value = BaseARM64Transform.MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FSqrt32, context.Result, value);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::SquareRoot64")]
	private static void SquareRoot64(Context context, Transform transform)
	{
		var value = BaseARM64Transform.MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FSqrt64, context.Result, value);
	}
}
