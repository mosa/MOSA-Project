// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32.Instructions;
using Mosa.Compiler.ARM32.Transforms;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::SquareRoot")]
	private static void SquareRoot(Context context, Transform transform)
	{
		var value = BaseARM32Transform.MoveConstantToFloatRegister(transform, context, context.Operand1);

		context.SetInstruction(global::Mosa.Compiler.ARM32.Instructions.SquareRoot.Instance, context.Result, value);
	}
}
