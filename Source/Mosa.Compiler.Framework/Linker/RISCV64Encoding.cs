// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;

namespace Mosa.Compiler.Framework.Linker;

internal static class RISCV64Encoding
{
	public static uint EncodeBranch(uint instruction, long displacement)
	{
		if ((displacement & 3) != 0 || displacement < -4096 || displacement > 4092)
			throw new CompilerException("RISC-V fixed-width branch displacement must be four-byte aligned and fit in a signed 13-bit byte offset.");

		var immediate = (uint)displacement;
		return (instruction & 0x01FFF07F)
			| (((immediate >> 12) & 1) << 31)
			| (((immediate >> 5) & 0x3F) << 25)
			| (((immediate >> 1) & 0xF) << 8)
			| (((immediate >> 11) & 1) << 7);
	}

	public static uint EncodeJump(uint instruction, long displacement)
	{
		if ((displacement & 3) != 0 || displacement < -1048576 || displacement > 1048572)
			throw new CompilerException("RISC-V fixed-width jump displacement must be four-byte aligned and fit in a signed 21-bit byte offset.");

		var immediate = (uint)displacement;
		return (instruction & 0x00000FFF)
			| (((immediate >> 20) & 1) << 31)
			| (((immediate >> 1) & 0x3FF) << 21)
			| (((immediate >> 11) & 1) << 20)
			| (((immediate >> 12) & 0xFF) << 12);
	}

	public static uint EncodeUpperImmediate(uint instruction, long displacement)
	{
		var upper = (displacement + 0x800) >> 12;
		if (upper < -0x80000 || upper > 0x7FFFF)
			throw new CompilerException("RISC-V PC-relative upper immediate is out of range.");
		return (instruction & 0x00000FFF) | (((uint)upper & 0xFFFFF) << 12);
	}

	public static uint EncodeLowerImmediate(uint instruction, long displacement)
	{
		var upper = (displacement + 0x800) >> 12;
		var lower = displacement - (upper << 12);
		if (lower is < -2048 or > 2047)
			throw new CompilerException("RISC-V PC-relative low immediate is out of range.");
		return (instruction & 0x000FFFFF) | (((uint)lower & 0xFFF) << 20);
	}

	public static (uint Upper, uint Lower) EncodeCall(long displacement)
	{
		const long minimum = -(1L << 31);
		const long maximum = (1L << 31) - 2049;
		if (displacement < minimum || displacement > maximum)
			throw new CompilerException("RISC-V call displacement does not fit the fixed AUIPC/JALR sequence.");

		var upper = (displacement + 0x800) >> 12;
		var lower = displacement - (upper << 12);
		if (lower is < -2048 or > 2047)
			throw new CompilerException("RISC-V call displacement produced an invalid low immediate.");

		var upperInstruction = 0x00000097u | (((uint)upper & 0xFFFFF) << 12); // auipc ra, upper
		var lowerInstruction = 0x000080E7u | (((uint)lower & 0xFFF) << 20);   // jalr ra, lower(ra)
		return (upperInstruction, lowerInstruction);
	}
}
