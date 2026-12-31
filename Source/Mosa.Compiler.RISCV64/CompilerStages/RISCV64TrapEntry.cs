// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Runtime.RISCV64;

namespace Mosa.Compiler.RISCV64.CompilerStages;

/// <summary>
/// Emits the raw S-mode trap entry. The saved frame occupies the top of a
/// dedicated stack; managed calls grow down through the remaining stack space.
/// </summary>
internal static class RISCV64TrapEntry
{
	public const string SymbolName = "$RISCV64$TrapEntry";

	public static void Emit(MosaLinker linker, string dispatcherSymbol)
	{
		linker.DefineSymbol(InitialLayout.TrapStackSymbol, SectionKind.BSS, InitialLayout.TrapStackAlignment, InitialLayout.TrapStackSize);
		var instructions = BuildInstructions();
		var symbol = linker.DefineSymbol(SymbolName, SectionKind.Text, 4, (uint)(instructions.Count * sizeof(uint)));
		var writer = new BinaryWriter(symbol.Stream);
		for (var index = 0; index < instructions.Count; index++)
			writer.Write(instructions[index]);

		var callOffset = FindDispatcherCallOffset(instructions);
		linker.Link(LinkType.RISCV64Call, SymbolName, callOffset, dispatcherSymbol, 0, 0, 32, 0, 64);
	}

	internal static List<uint> BuildInstructions()
	{
		var instructions = new List<uint>
		{
			EncodeCsr(5, 0x140, 1, 5),                         // csrrw t0, sscratch, t0: t0=stack top, sscratch=old t0
			0x00028063u,                                      // beq t0, zero, 0: nested dispatch halts before frame writes
			EncodeAddi(5, 5, -TrapFrame.Size),              // addi t0, t0, -TrapFrame.Size: t0=frame
			EncodeStore(6, 5, TrapFrame.RegisterOffset(6)), // save original t1 before using it as scratch
			EncodeCsr(6, 0x140, 1, 0),                      // csrrw t1, sscratch, zero: t1=old t0, sscratch=active sentinel
			EncodeStore(6, 5, TrapFrame.RegisterOffset(5)), // save original t0
		};

		for (var register = 1; register < 32; register++)
		{
			if (register == 2 || register == 5 || register == 6)
				continue;
			instructions.Add(EncodeStore(register, 5, TrapFrame.RegisterOffset(register)));
		}
		instructions.Add(EncodeStore(2, 5, TrapFrame.StackPointerOffset));

		instructions.Add(EncodeCsr(6, 0x141, 2));            // csrrs t1, sepc, zero
		instructions.Add(EncodeStore(6, 5, TrapFrame.ExceptionPCOffset));
		instructions.Add(EncodeCsr(6, 0x100, 2));            // csrrs t1, sstatus, zero
		instructions.Add(EncodeStore(6, 5, TrapFrame.StatusOffset));
		instructions.Add(EncodeCsr(6, 0x142, 2));            // csrrs t1, scause, zero
		instructions.Add(EncodeStore(6, 5, TrapFrame.CauseOffset));
		instructions.Add(EncodeCsr(6, 0x143, 2));            // csrrs t1, stval, zero
		instructions.Add(EncodeStore(6, 5, TrapFrame.ValueOffset));
		instructions.Add(0x00002337u);                       // lui t1, 0x2: sstatus.FS Initial
		instructions.Add(EncodeCsr(0, 0x100, 2, 6));         // csrrs zero, sstatus, t1: permit FP saves
		instructions.Add(EncodeCsr(6, 0x003, 2));            // csrrs t1, fcsr, zero
		instructions.Add(EncodeStore(6, 5, TrapFrame.FloatingPointControlOffset));
		for (var register = 0; register < 32; register++)
			instructions.Add(EncodeFloatingStore(register, 5, TrapFrame.FloatingPointRegisterOffset(register)));

		instructions.Add(EncodeAddi(2, 5, -16));             // addi sp, t0, -16: reserve the managed argument area
		instructions.Add(EncodeStore(5, 2, 0));              // sd t0, 0(sp): first managed argument
		instructions.Add(0x00000097u);                       // auipc ra, dispatcher HI20 (relocated)
		instructions.Add(0x000080E7u);                       // jalr ra, dispatcher LO12(ra) (relocated)
		instructions.Add(EncodeAddi(5, 2, 16));               // addi t0, sp, 16: recover frame from ABI-restored sp

		instructions.Add(EncodeLoad(6, 5, TrapFrame.ExceptionPCOffset));
		instructions.Add(EncodeCsr(0, 0x141, 1, 6));         // csrrw zero, sepc, t1
		instructions.Add(0x00002337u);                       // lui t1, 0x2: re-enable FP for return loads
		instructions.Add(EncodeCsr(0, 0x100, 2, 6));         // csrrs zero, sstatus, t1
		instructions.Add(EncodeLoad(6, 5, TrapFrame.FloatingPointControlOffset));
		instructions.Add(EncodeCsr(0, 0x003, 1, 6));         // csrrw zero, fcsr, t1
		for (var register = 0; register < 32; register++)
			instructions.Add(EncodeFloatingLoad(register, 5, TrapFrame.FloatingPointRegisterOffset(register)));
		for (var register = 1; register < 32; register++)
		{
			if (register == 2 || register == 5 || register == 6)
				continue;
			instructions.Add(EncodeLoad(register, 5, TrapFrame.RegisterOffset(register)));
		}

		instructions.Add(EncodeLoad(6, 5, TrapFrame.StatusOffset));
		instructions.Add(EncodeCsr(0, 0x100, 1, 6));         // restore original status after FP; hardware cleared SIE
		instructions.Add(EncodeAddi(6, 0, 0x22));            // addi t1, zero, sstatus.SIE | sstatus.SPIE
		instructions.Add(EncodeCsr(0, 0x100, 3, 6));         // csrrc zero, sstatus, t1: keep interrupts disabled in stub
		instructions.Add(EncodeLoad(6, 5, TrapFrame.StatusOffset));
		instructions.Add(EncodeI(0x13, 6, 7, 6, 0x20));       // andi t1, t1, sstatus.SPIE: sret restores saved SIE
		instructions.Add(EncodeCsr(0, 0x100, 2, 6));         // csrrs zero, sstatus, t1: set SPIE from saved SIE
		instructions.Add(EncodeAddi(6, 5, TrapFrame.Size));   // addi t1, t0, TrapFrame.Size: stack top
		instructions.Add(EncodeCsr(0, 0x140, 1, 6));         // csrrw zero, sscratch, t1: restore positive stack top
		instructions.Add(EncodeLoad(2, 5, TrapFrame.StackPointerOffset));
		instructions.Add(EncodeLoad(6, 5, TrapFrame.RegisterOffset(6)));
		instructions.Add(EncodeLoad(5, 5, TrapFrame.RegisterOffset(5)));
		instructions.Add(0x10200073u);                       // sret
		return instructions;
	}

	private static int FindDispatcherCallOffset(List<uint> instructions)
	{
		for (var index = 0; index < instructions.Count; index++)
			if (instructions[index] == 0x00000097u)
				return index * sizeof(uint);
		throw new InvalidOperationException("RISC-V trap dispatcher call sequence is missing.");
	}

	private static uint EncodeAddi(int destination, int source, int immediate) => EncodeI(0x13, destination, 0, source, immediate);
	private static uint EncodeLoad(int destination, int source, int offset) => EncodeI(0x03, destination, 3, source, offset);
	private static uint EncodeStore(int value, int source, int offset) => EncodeS(0x23, 3, source, value, offset);
	private static uint EncodeFloatingLoad(int destination, int source, int offset) => EncodeI(0x07, destination, 3, source, offset);
	private static uint EncodeFloatingStore(int value, int source, int offset) => EncodeS(0x27, 3, source, value, offset);
	private static uint EncodeCsr(int destination, int csr, int operation, int source = 0) => EncodeI(0x73, destination, operation, source, csr);

	private static uint EncodeI(uint opcode, int destination, int function, int source, int immediate) =>
		opcode | (uint)destination << 7 | (uint)function << 12 | (uint)source << 15 | ((uint)immediate & 0xFFF) << 20;

	private static uint EncodeS(uint opcode, int function, int source, int value, int immediate) =>
		opcode | ((uint)immediate & 0x1F) << 7 | (uint)function << 12 | (uint)source << 15 | (uint)value << 20 | ((uint)immediate & 0xFE0) << 20;
}
