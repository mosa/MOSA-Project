// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

internal static class Multiply
{
	public static void Transform(Transform transform, Context context, bool is64Bit, bool unsigned)
	{
		Framework.Transform.MoveConstantRight(context);
		var operand1 = Materialize(transform, context, context.Operand1, is64Bit, unsigned);
		var operand2 = Materialize(transform, context, context.Operand2, is64Bit, unsigned);
		context.SetInstruction(is64Bit ? ARM64.Mul64 : ARM64.Mul32, context.Result, operand1, operand2);
	}

	private static Operand Materialize(Transform transform, Context context, Operand operand, bool is64Bit, bool unsigned)
	{
		operand = BaseARM32Transform.MoveConstantToRegister(transform, context, operand);
		if (!is64Bit || !operand.IsInt32)
			return operand;

		var extended = transform.VirtualRegisters.Allocate64();
		context.InsertBefore().SetInstruction(unsigned ? ARM64.Mov32 : ARM64.Sxtw64, extended, operand);
		return extended;
	}
}
