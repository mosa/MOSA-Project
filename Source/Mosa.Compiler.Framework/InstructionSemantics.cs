// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework;

public static class InstructionSemantics
{
	public static bool IsIntegerDivisionOrRemainder(BaseInstruction instruction)
	{
		return instruction == IR.DivSigned32
			|| instruction == IR.DivSigned64
			|| instruction == IR.DivUnsigned32
			|| instruction == IR.DivUnsigned64
			|| instruction == IR.RemSigned32
			|| instruction == IR.RemSigned64
			|| instruction == IR.RemUnsigned32
			|| instruction == IR.RemUnsigned64;
	}
}
