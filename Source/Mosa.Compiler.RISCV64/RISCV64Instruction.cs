// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Platform;

namespace Mosa.Compiler.RISCV64;

public enum RISCV64Format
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

public abstract class RISCV64Instruction : BasePlatformInstruction
{
	protected RISCV64Instruction(byte resultCount, byte operandCount)
		: base(resultCount, operandCount)
	{
	}

	public override string FamilyName => "RISCV64";

	public static void Emit(Node node, OpcodeEncoder opcodeEncoder, RISCV64Format format, uint opcode, uint funct3 = 0, uint funct7 = 0, uint roundingMode = uint.MaxValue)
	{
		switch (format)
		{
			case RISCV64Format.R:
				EmitR(node, opcodeEncoder, opcode, funct3, funct7);
				break;

			case RISCV64Format.I:
				EmitI(node, opcodeEncoder, opcode, funct3);
				break;

			case RISCV64Format.IShift:
				EmitIShift(node, opcodeEncoder, opcode, funct3, funct7, 63);
				break;

			case RISCV64Format.IShiftW:
				EmitIShift(node, opcodeEncoder, opcode, funct3, funct7, 31);
				break;

			case RISCV64Format.S:
				EmitS(node, opcodeEncoder, opcode, funct3);
				break;

			case RISCV64Format.B:
				EmitB(node, opcodeEncoder, opcode, funct3);
				break;

			case RISCV64Format.U:
				EmitU(node, opcodeEncoder, opcode);
				break;

			case RISCV64Format.J:
				EmitJ(node, opcodeEncoder, opcode);
				break;

			case RISCV64Format.Address:
				EmitAddress(node, opcodeEncoder);
				break;

			case RISCV64Format.Call:
				EmitCall(node, opcodeEncoder);
				break;

			case RISCV64Format.CallRegister:
				EmitCallRegister(node, opcodeEncoder);
				break;

			case RISCV64Format.System:
				opcodeEncoder.Append32Bits(opcode);
				break;

			case RISCV64Format.CSR:
				EmitCSR(node, opcodeEncoder, opcode, funct3);
				break;

			case RISCV64Format.FConvert:
				EmitFConvert(node, opcodeEncoder, opcode, funct3, funct7, roundingMode);
				break;

			default:
				throw new CompilerException($"Invalid RISC-V instruction format: {format}");
		}

		System.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());
	}

	private static void EmitR(Node node, OpcodeEncoder opcodeEncoder, uint opcode, uint funct3, uint funct7)
	{
		var rd = Register(node.Result);
		var rs1 = Register(node.Operand1);
		var rs2 = Register(node.Operand2);
		var word = opcode | (rd << 7) | (funct3 << 12) | (rs1 << 15) | (rs2 << 20) | (funct7 << 25);
		opcodeEncoder.Append32Bits(word);
	}

	private static void EmitI(Node node, OpcodeEncoder opcodeEncoder, uint opcode, uint funct3)
	{
		var rd = Register(node.Result);
		var rs1 = Register(node.Operand1);
		var immediate = Immediate12(node.Operand2);
		var word = opcode | (rd << 7) | (funct3 << 12) | (rs1 << 15) | ((uint)immediate << 20);
		opcodeEncoder.Append32Bits(word);
	}

	private static void EmitIShift(Node node, OpcodeEncoder opcodeEncoder, uint opcode, uint funct3, uint funct7, uint maximum)
	{
		var rd = Register(node.Result);
		var rs1 = Register(node.Operand1);
		if (node.Operand2?.IsResolvedConstant != true || node.Operand2.ConstantUnsigned64 > maximum)
			throw new CompilerException($"RISC-V shift amount must be between 0 and {maximum}: {node}");
		var immediate = (uint)node.Operand2.ConstantUnsigned64;
		var word = opcode | (rd << 7) | (funct3 << 12) | (rs1 << 15) | (immediate << 20) | (funct7 << 25);
		opcodeEncoder.Append32Bits(word);
	}

	private static void EmitS(Node node, OpcodeEncoder opcodeEncoder, uint opcode, uint funct3)
	{
		var rs1 = Register(node.Operand1);
		var immediate = (uint)Immediate12(node.Operand2);
		var rs2 = node.Operand3.IsResolvedConstant && SignedConstant(node.Operand3) == 0 ? 0 : Register(node.Operand3);
		var word = opcode | ((immediate & 0x1F) << 7) | (funct3 << 12) | (rs1 << 15) | (rs2 << 20) | ((immediate >> 5) << 25);
		opcodeEncoder.Append32Bits(word);
	}

	private static void EmitB(Node node, OpcodeEncoder opcodeEncoder, uint opcode, uint funct3)
	{
		var rs1 = Register(node.Operand1);
		var rs2 = Register(node.Operand2);
		var word = opcode | (funct3 << 12) | (rs1 << 15) | (rs2 << 20);

		if (node.BranchTargets != null && node.BranchTargets.Count != 0)
		{
			opcodeEncoder.EmitRISCVBranch(node.BranchTarget1.Label, word);
			return;
		}

		if (node.Operand3?.IsUnresolvedConstant == true)
		{
			opcodeEncoder.EmitRISCVBranch(node.Operand3, word);
			return;
		}

		throw new CompilerException($"Invalid RISC-V branch target: {node}");
	}

	private static void EmitU(Node node, OpcodeEncoder opcodeEncoder, uint opcode)
	{
		var rd = Register(node.Result);
		var immediate = node.Operand1;
		if (!immediate.IsConstant)
			throw new CompilerException($"Invalid RISC-V upper immediate: {node}");

		if (immediate.IsResolvedConstant)
		{
			var value = immediate.ConstantUnsigned64;
			if (value > 0xFFFFF)
				throw new CompilerException($"RISC-V upper immediate exceeds 20 bits: {node}");
			opcodeEncoder.Append32Bits(opcode | (rd << 7) | ((uint)value << 12));
			return;
		}

		opcodeEncoder.EmitRISCVUpperImmediate(immediate, opcode | (rd << 7));
	}

	private static void EmitJ(Node node, OpcodeEncoder opcodeEncoder, uint opcode)
	{
		var rd = node.Result == null ? 0 : Register(node.Result);
		var word = opcode | (rd << 7);

		if (node.BranchTargets != null && node.BranchTargets.Count != 0)
		{
			opcodeEncoder.EmitRISCVJump(node.BranchTarget1.Label, word);
			return;
		}

		if (node.Operand1?.IsUnresolvedConstant == true)
		{
			opcodeEncoder.EmitRISCVJump(node.Operand1, word);
			return;
		}

		throw new CompilerException($"Invalid RISC-V jump target: {node}");
	}

	private static void EmitAddress(Node node, OpcodeEncoder opcodeEncoder)
	{
		var destination = Register(node.Result);
		var upper = 0x00000017u | destination << 7; // auipc destination, 0
		var lower = 0x00000013u | destination << 7 | destination << 15; // addi destination, destination, 0
		if (node.BranchTargetsCount != 0)
		{
			opcodeEncoder.EmitRISCVAddress(node.BranchTarget1.Label, upper, lower);
			return;
		}
		if (node.Operand1?.IsUnresolvedConstant != true)
			throw new CompilerException($"Invalid RISC-V address target: {node}");
		opcodeEncoder.EmitRISCVAddress(node.Operand1, upper, lower);
	}

	private static void EmitCall(Node node, OpcodeEncoder opcodeEncoder)
	{
		if (node.Operand1?.IsUnresolvedConstant != true)
			throw new CompilerException($"Invalid RISC-V call target: {node}");

		opcodeEncoder.EmitRISCVCall(node.Operand1);
	}

	private static void EmitCallRegister(Node node, OpcodeEncoder opcodeEncoder)
	{
		var target = Register(node.Operand1);
		var word = 0x000000E7u | (target << 15); // jalr ra, 0(target)
		opcodeEncoder.Append32Bits(word);
	}

	private static void EmitCSR(Node node, OpcodeEncoder opcodeEncoder, uint opcode, uint funct3)
	{
		var rd = node.Result == null ? 0 : Register(node.Result);
		var rs1 = node.Operand1 == null ? 0 : Register(node.Operand1);
		if (node.Operand2?.IsResolvedConstant != true || node.Operand2.ConstantUnsigned64 > 0xFFF)
			throw new CompilerException($"Invalid RISC-V CSR address: {node}");
		var csr = (uint)node.Operand2.ConstantUnsigned64;
		var word = opcode | (rd << 7) | (funct3 << 12) | (rs1 << 15) | (csr << 20);
		opcodeEncoder.Append32Bits(word);
	}

	private static void EmitFConvert(Node node, OpcodeEncoder opcodeEncoder, uint opcode, uint funct3, uint funct7, uint roundingMode)
	{
		var rd = Register(node.Result);
		var rs1 = Register(node.Operand1);
		if (roundingMode > 7)
			throw new CompilerException($"RISC-V floating-point conversion requires an explicit rounding mode: {node}");
		var word = opcode | (rd << 7) | (roundingMode << 12) | (rs1 << 15) | (funct3 << 20) | (funct7 << 25);
		opcodeEncoder.Append32Bits(word);
	}

	private static uint Register(Operand operand)
	{
		if (operand?.IsPhysicalRegister != true || operand.Register.IsSpecial &&
			operand.Register != CPURegister.Zero && operand.Register != CPURegister.GP && operand.Register != CPURegister.TP)
			throw new CompilerException($"RISC-V instruction requires a physical register: {operand}");
		return operand.Register.RegisterCode;
	}

	private static int Immediate12(Operand operand)
	{
		if (operand?.IsResolved != true || !operand.IsConstant && !operand.IsOnStack)
			throw new CompilerException($"RISC-V instruction requires a resolved immediate: {operand}");
		var value = SignedConstant(operand);
		if (value is < -2048 or > 2047)
			throw new CompilerException($"RISC-V signed 12-bit immediate is out of range: {value}");
		return (int)value;
	}

	internal static long SignedConstant(Operand operand)
	{
		return operand.IsInt32 ? (int)operand.ConstantUnsigned64 : operand.ConstantSigned64;
	}
}
