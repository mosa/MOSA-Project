// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.Compiler.Framework.Linker;

namespace Mosa.Compiler.ARM64.CompilerStages;

internal static class ExceptionVectorTable
{
	public const string SymbolName = "$ExceptionVectorTable";

	private const int VectorCount = 16;
	private const int VectorStride = 0x80;
	private const int StubOffset = 0x800;
	private const int StubStride = 16;
	private const int CommonHandlerOffset = 0x1000;
	private const int DispatcherPointerOffset = 0x1100;
	private const int TableSize = DispatcherPointerOffset + 8;
	private const int ContextSize = 304;

	public static void Emit(MosaLinker linker, PatchType nativePatchType, string dispatcherSymbol)
	{
		var symbol = linker.DefineSymbol(SymbolName, SectionKind.Text, 0x800, TableSize);
		var writer = new BinaryWriter(symbol.Stream);

		for (var offset = 0; offset < TableSize; offset += sizeof(uint))
			WriteInstruction(writer, offset, 0xD4200000);

		for (var vector = 0; vector < VectorCount; vector++)
		{
			var stubOffset = StubOffset + vector * StubStride;
			WriteInstruction(writer, vector * VectorStride, EncodeBranch(vector * VectorStride, stubOffset));
			WriteInstruction(writer, stubOffset, 0xD10043FF);
			WriteInstruction(writer, stubOffset + 4, EncodeStorePair(16, 17, 0));
			WriteInstruction(writer, stubOffset + 8, 0xD2800010 | (uint)(vector << 5));
			WriteInstruction(writer, stubOffset + 12, EncodeBranch(stubOffset + 12, CommonHandlerOffset));
		}

		var handler = BuildCommonHandler(DispatcherPointerOffset);
		if (handler.Count * sizeof(uint) > DispatcherPointerOffset - CommonHandlerOffset)
			throw new InvalidOperationException("The ARM64 exception handler overlaps its dispatcher pointer.");

		for (var index = 0; index < handler.Count; index++)
			WriteInstruction(writer, CommonHandlerOffset + index * sizeof(uint), handler[index]);

		linker.Link(LinkType.AbsoluteAddress, nativePatchType, symbol, DispatcherPointerOffset, dispatcherSymbol, 0);
		writer.SetPosition(DispatcherPointerOffset);
		writer.WriteZeroBytes(sizeof(ulong));
	}

	private static List<uint> BuildCommonHandler(int dispatcherPointerOffset)
	{
		var instructions = new List<uint>
		{
			EncodeSubSp(ContextSize),
			EncodeStore(16, 248),
			EncodeLoadPair(16, 17, ContextSize),
			EncodeStorePair(16, 17, 128)
		};

		for (var register = 0; register < 16; register += 2)
			instructions.Add(EncodeStorePair(register, register + 1, register * 8));

		for (var register = 18; register <= 28; register += 2)
			instructions.Add(EncodeStorePair(register, register + 1, 144 + (register - 18) * 8));

		instructions.Add(EncodeStore(30, 240));
		instructions.Add(0x910503F0);
		instructions.Add(EncodeStore(16, 256));
		instructions.Add(0xD5385210);
		instructions.Add(EncodeStore(16, 264));
		instructions.Add(0xD5386010);
		instructions.Add(EncodeStore(16, 272));
		instructions.Add(0xD5384030);
		instructions.Add(EncodeStore(16, 280));
		instructions.Add(0xD5384010);
		instructions.Add(EncodeStore(16, 288));
		instructions.Add(0x910003E0);
		// Managed ARM64 calls pass their arguments on the stack, not in x0.
		instructions.Add(EncodeSubSp(16));
		instructions.Add(EncodeStore(0, 0));

		var dispatcherLoadOffset = CommonHandlerOffset + instructions.Count * sizeof(uint);
		instructions.Add(EncodeLoadLiteralX16(dispatcherLoadOffset, dispatcherPointerOffset));
		instructions.Add(0xD63F0200);
		instructions.Add(EncodeAddSp(16));
		instructions.Add(EncodeLoad(16, 280));
		instructions.Add(0xD5184030);
		instructions.Add(EncodeLoad(16, 288));
		instructions.Add(0xD5184010);

		for (var register = 0; register < 16; register += 2)
			instructions.Add(EncodeLoadPair(register, register + 1, register * 8));

		for (var register = 18; register <= 28; register += 2)
			instructions.Add(EncodeLoadPair(register, register + 1, 144 + (register - 18) * 8));

		instructions.Add(EncodeLoad(30, 240));
		instructions.Add(EncodeAddSp(ContextSize));
		instructions.Add(EncodeLoadPair(16, 17, 0));
		instructions.Add(EncodeAddSp(16));
		instructions.Add(0xD69F03E0);

		return instructions;
	}

	private static uint EncodeBranch(int instructionOffset, int targetOffset)
	{
		var displacement = targetOffset - instructionOffset;
		if ((displacement & 3) != 0 || displacement < -(1 << 27) || displacement >= (1 << 27))
			throw new InvalidOperationException("The ARM64 exception vector branch target is out of range.");

		return 0x14000000 | ((uint)(displacement >> 2) & 0x03FFFFFF);
	}

	private static uint EncodeLoadLiteralX16(int instructionOffset, int literalOffset)
	{
		var displacement = literalOffset - instructionOffset;
		if ((displacement & 3) != 0 || displacement < -(1 << 20) || displacement >= (1 << 20))
			throw new InvalidOperationException("The ARM64 exception dispatcher pointer is out of range.");

		return 0x58000010 | ((uint)(displacement >> 2) & 0x7FFFF) << 5;
	}

	private static uint EncodeSubSp(uint immediate) => 0xD1000000 | immediate << 10 | 31u << 5 | 31u;

	private static uint EncodeAddSp(uint immediate) => 0x91000000 | immediate << 10 | 31u << 5 | 31u;

	private static uint EncodeStorePair(int firstRegister, int secondRegister, int offset) =>
		0xA9000000 | (uint)(offset / 8) << 15 | (uint)secondRegister << 10 | 31u << 5 | (uint)firstRegister;

	private static uint EncodeLoadPair(int firstRegister, int secondRegister, int offset) =>
		0xA9400000 | (uint)(offset / 8) << 15 | (uint)secondRegister << 10 | 31u << 5 | (uint)firstRegister;

	private static uint EncodeStore(int register, int offset) =>
		0xF9000000 | (uint)(offset / 8) << 10 | 31u << 5 | (uint)register;

	private static uint EncodeLoad(int register, int offset) =>
		0xF9400000 | (uint)(offset / 8) << 10 | 31u << 5 | (uint)register;

	private static void WriteInstruction(BinaryWriter writer, int offset, uint instruction)
	{
		writer.SetPosition(offset);
		writer.Write(instruction);
	}
}
