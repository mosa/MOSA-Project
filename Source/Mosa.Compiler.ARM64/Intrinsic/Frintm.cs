// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64.Transforms;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::Frintm32")]
	private static void Frintm32(Context context, Transform transform)
	{
		var value = BaseARM64Transform.MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Frintm32, context.Result, value);
	}

	[IntrinsicMethod("Mosa.Compiler.ARM64.Intrinsic::Frintm64")]
	private static void Frintm64(Context context, Transform transform)
	{
		var value = BaseARM64Transform.MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.Frintm64, context.Result, value);
	}
}
