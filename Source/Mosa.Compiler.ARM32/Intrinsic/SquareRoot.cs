// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32.Transforms;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::SquareRootDouble")]
	private static void SquareRootDouble(Context context, Transform transform)
	{
		var value = BaseARM32Transform.MoveConstantToFloatRegister(transform, context, context.Operand1);

		context.SetInstruction(global::Mosa.Compiler.ARM32.SquareRootDouble.Instance, context.Result, value);
	}
}
