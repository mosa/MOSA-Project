// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.FixedRegisters;

internal static class PortOperand
{
	internal static bool IsImmediate(Operand operand)
		=> operand.IsResolvedConstant && operand.IsInteger && operand.ConstantUnsigned64 <= byte.MaxValue;

	internal static bool IsEncodable(Operand operand)
		=> IsImmediate(operand) || (operand.IsPhysicalRegister && operand.Register == CPURegister.EDX);
}
