// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.SourceCodeGenerator;

internal enum RISCV64Format
{
	R,
	I,
	IShift,
	IShiftW,
	S,
	B,
	U,
	J,
	Address,
	Call,
	CallRegister,
	System,
	CSR,
	FConvert,
}
