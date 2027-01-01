// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Runtime.RISCV64;

namespace Mosa.Compiler.RISCV64.CompilerStages;

/// <summary>
/// Emits the raw S-mode trap entry. Each interrupted context keeps its frame at
/// a fixed location on its own stack; managed dispatch uses the dedicated stack.
/// </summary>
internal static class RISCV64TrapEntry
{
	public const string SymbolName = "$RISCV64$TrapEntry";
	public const string ContextRestoreSymbolName = "$RISCV64$ContextRestore";

	public static int ContextRestoreOffset
	{
		get
		{
			BuildInstructions(out var offset);
			return offset;
		}
	}

	public static void Emit(MosaLinker linker, string dispatcherSymbol)
	{
		linker.DefineSymbol(InitialLayout.TrapStackSymbol, SectionKind.BSS, InitialLayout.TrapStackAlignment, InitialLayout.TrapStackSize);
		var instructions = BuildInstructions(out _);
		var symbol = linker.DefineSymbol(SymbolName, SectionKind.Text, 4, (uint)(instructions.Count * sizeof(uint)));
		var writer = new BinaryWriter(symbol.Stream);
		for (var index = 0; index < instructions.Count; index++)
			writer.Write(instructions[index]);

		var callOffset = FindDispatcherCallOffset(instructions);
		linker.Link(LinkType.RISCV64Call, SymbolName, callOffset, dispatcherSymbol, 0, 0, 32, 0, 64);
		var trapStackOffset = FindTrapStackAddressOffset(instructions);
		linker.Link(LinkType.RISCV64PCRelHi20, SymbolName, trapStackOffset, InitialLayout.TrapStackSymbol,
			InitialLayout.TrapStackSize - 16, 12, 20, 0, 32);
		linker.Link(LinkType.RISCV64PCRelLo12I, SymbolName, trapStackOffset + sizeof(uint), SymbolName, trapStackOffset, 20, 12, 0, 32);
		EmitContextRestoreTrampoline(linker);
	}

	private static void EmitContextRestoreTrampoline(MosaLinker linker)
	{
		var instructions = new List<uint>
		{
			EncodeI(0x17, 6, 0, 0, 0), // auipc t1, shared restore HI20 (relocated)
			EncodeI(0x67, 0, 0, 6, 0), // jalr zero, shared restore LO12(t1); t0 is the frame
		};
		var symbol = linker.DefineSymbol(ContextRestoreSymbolName, SectionKind.Text, 4, (uint)(instructions.Count * sizeof(uint)));
		var writer = new BinaryWriter(symbol.Stream);
		foreach (var instruction in instructions)
			writer.Write(instruction);
		linker.Link(LinkType.RISCV64PCRelHi20, ContextRestoreSymbolName, 0, SymbolName, ContextRestoreOffset, 12, 20, 0, 32);
		linker.Link(LinkType.RISCV64PCRelLo12I, ContextRestoreSymbolName, sizeof(uint), ContextRestoreSymbolName, 0, 20, 12, 0, 32);
	}

	internal static List<uint> BuildInstructions() => BuildInstructions(out _);

	internal static List<uint> BuildInstructions(out int contextRestoreOffset)
	{
		var instructions = new List<uint>
		{
			EncodeCsr(5, 0x140, 1, 5),                         // csrrw t0, sscratch, t0: preserve original t0
			0x00028063u,                                      // beq t0, zero, 0: nested dispatch halts before frame writes
			EncodeCsr(5, 0x140, 1, 0),                         // csrrw t0, sscratch, zero: original t0 and active sentinel
			EncodeStore(6, 4, TrapFrame.RegisterOffset(6) - TrapFrame.Size), // save original t1 at frame+48
			EncodeStore(5, 4, TrapFrame.RegisterOffset(5) - TrapFrame.Size), // save original t0 at frame+40
			EncodeAddi(5, 4, -TrapFrame.Size),                 // addi t0, tp, -560: fixed frame at the owning stack top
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

		instructions.Add(EncodeAddi(3, 5, 0));                // addi gp, t0, zero: preserve the frame across managed dispatch
		instructions.Add(EncodeI(0x17, 6, 0, 0, 0));         // auipc t1, dedicated dispatch stack HI20 (relocated)
		instructions.Add(EncodeAddi(2, 6, 0));                // addi sp, t1, dedicated dispatch stack LO12 (relocated)
		instructions.Add(EncodeAddi(2, 2, -16));              // addi sp, sp, -16: reserve the managed argument area
		instructions.Add(EncodeStore(3, 2, 0));               // sd gp, 0(sp): first managed argument
		instructions.Add(0x00000097u);                       // auipc ra, dispatcher HI20 (relocated)
		instructions.Add(0x000080E7u);                       // jalr ra, dispatcher LO12(ra) (relocated)
		instructions.Add(EncodeAddi(5, 3, 0));                // addi t0, gp, zero: recover the owning frame

		contextRestoreOffset = instructions.Count * sizeof(uint);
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
		instructions.Add(EncodeCsr(0, 0x100, 1, 6));         // restore saved status before final FP/interrupt setup
		instructions.Add(0x00002337u);                       // lui t1, 0x2: FS Initial remains enabled after sret
		instructions.Add(EncodeCsr(0, 0x100, 2, 6));         // csrrs zero, sstatus, t1
		instructions.Add(EncodeAddi(6, 0, 0x22));            // addi t1, zero, sstatus.SIE | sstatus.SPIE
		instructions.Add(EncodeCsr(0, 0x100, 3, 6));         // csrrc zero, sstatus, t1: keep interrupts disabled in stub
		instructions.Add(EncodeLoad(6, 5, TrapFrame.StatusOffset));
		instructions.Add(EncodeI(0x13, 6, 7, 6, 0x20));       // andi t1, t1, sstatus.SPIE: saved SIE, not saved SPIE
		instructions.Add(EncodeAddi(6, 6, 0x100));            // addi t1, t1, sstatus.SPP: always return to S-mode
		instructions.Add(EncodeCsr(0, 0x100, 2, 6));         // csrrs zero, sstatus, t1: sret restores saved SIE
		instructions.Add(EncodeAddi(6, 0, 1));                // addi t1, zero, 1: nonzero idle token
		instructions.Add(EncodeCsr(0, 0x140, 1, 6));         // csrrw zero, sscratch, t1: armed for the next trap
		instructions.Add(EncodeLoad(4, 5, TrapFrame.RegisterOffset(4)));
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

	private static int FindTrapStackAddressOffset(List<uint> instructions)
	{
		var address = EncodeI(0x17, 6, 0, 0, 0);
		for (var index = 0; index + 1 < instructions.Count; index++)
			if (instructions[index] == address && instructions[index + 1] == EncodeAddi(2, 6, 0))
				return index * sizeof(uint);
		throw new InvalidOperationException("RISC-V trap dispatch stack address sequence is missing.");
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
