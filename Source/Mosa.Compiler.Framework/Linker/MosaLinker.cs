// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Common;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Utility.Configuration;

namespace Mosa.Compiler.Framework.Linker;

/// <summary>
/// Base Linker
/// </summary>
public sealed class MosaLinker
{
	public MosaSettings MosaSettings;

	public List<LinkerSymbol> Symbols { get; } = new List<LinkerSymbol>();

	private readonly Dictionary<string, LinkerSymbol> SymbolLookup = new Dictionary<string, LinkerSymbol>();

	public LinkerSymbol EntryPoint { get; set; }

	private readonly ElfLinker ElfLinker;

	private LinkerSymbol FirstSymbol { get; set; }

	public uint SectionAlignment => ElfLinker.SectionAlignment;

	public uint BaseFileOffset => ElfLinker.BaseFileOffset;

	public LinkerFormatType LinkerFormatType { get; }

	public LinkerSection[] Sections { get; } = new LinkerSection[4];

	public static readonly SectionKind[] SectionKinds = [SectionKind.Text, SectionKind.Data, SectionKind.ROData, SectionKind.BSS];

	public Compiler Compiler { get; set; }

	public MosaLinker(Compiler compiler)
	{
		Compiler = compiler;

		MosaSettings = compiler.MosaSettings;

		LinkerFormatType = MosaSettings.LinkerFormat == "elf64" ? LinkerFormatType.Elf64 : LinkerFormatType.Elf32;

		ElfLinker = new ElfLinker(this, LinkerFormatType, compiler.Architecture.GetElfMachineType(LinkerFormatType));

		AddSection(new LinkerSection(SectionKind.Text));
		AddSection(new LinkerSection(SectionKind.Data));
		AddSection(new LinkerSection(SectionKind.ROData));
		AddSection(new LinkerSection(SectionKind.BSS));
	}

	public void Emit(Stream stream)
	{
		ElfLinker.Emit(stream);
	}

	public void RegisterElfNote(string name, LinkerSymbol symbol)
	{
		if (LinkerFormatType != LinkerFormatType.Elf64)
			throw new NotSupportedException("PVH notes currently require ELF64");
		ElfLinker.RegisterNoteSection(name, symbol);
	}

	private void AddSection(LinkerSection linkerSection)
	{
		Sections[(int)linkerSection.SectionKind] = linkerSection;
	}

	public void Link(LinkType linkType, LinkerSymbol patchSymbol, long patchOffset, LinkerSymbol referenceSymbol, long referenceOffset, byte patchBitOffset, byte patchBitSize, byte patchValueShift)
	{
		Link(linkType, patchSymbol, patchOffset, referenceSymbol, referenceOffset, patchBitOffset, patchBitSize, patchValueShift, 0);
	}

	public void Link(LinkType linkType, LinkerSymbol patchSymbol, long patchOffset, LinkerSymbol referenceSymbol, long referenceOffset, byte patchBitOffset, byte patchBitSize, byte patchValueShift, byte patchContainerSize)
	{
		var linkRequest = new LinkRequest(linkType, patchSymbol, (int)patchOffset, patchBitOffset, patchBitSize, patchValueShift, referenceSymbol, referenceOffset, patchContainerSize);

		patchSymbol.AddPatch(linkRequest);
	}

	public void Link(LinkType linkType, PatchType patchType, LinkerSymbol patchSymbol, long patchOffset, LinkerSymbol referenceSymbol, long referenceOffset)
	{
		var linkRequest = new LinkRequest(linkType, patchType, patchSymbol, (int)patchOffset, referenceSymbol, referenceOffset);

		patchSymbol.AddPatch(linkRequest);
	}

	public void Link(LinkType linkType, string patchSymbolName, long patchOffset, string referenceSymbolName, long referenceOffset, byte patchBitOffset, byte patchBitSize, byte patchValueShift)
	{
		Link(linkType, patchSymbolName, patchOffset, referenceSymbolName, referenceOffset, patchBitOffset, patchBitSize, patchValueShift, 0);
	}

	public void Link(LinkType linkType, string patchSymbolName, long patchOffset, string referenceSymbolName, long referenceOffset, byte patchBitOffset, byte patchBitSize, byte patchValueShift, byte patchContainerSize)
	{
		var referenceSymbol = GetSymbol(referenceSymbolName);
		var patchSymbol = GetSymbol(patchSymbolName);

		Link(linkType, patchSymbol, patchOffset, referenceSymbol, referenceOffset, patchBitOffset, patchBitSize, patchValueShift, patchContainerSize);
	}

	public void Link(LinkType linkType, PatchType patchType, string patchSymbolName, long patchOffset, string referenceSymbolName, long referenceOffset)
	{
		var referenceSymbol = GetSymbol(referenceSymbolName);
		var patchObject = GetSymbol(patchSymbolName);

		Link(linkType, patchType, patchObject, patchOffset, referenceSymbol, referenceOffset);
	}

	public void Link(LinkType linkType, PatchType patchType, LinkerSymbol patchSymbol, long patchOffset, string referenceSymbolName, int referenceOffset)
	{
		var referenceObject = GetSymbol(referenceSymbolName);

		Link(linkType, patchType, patchSymbol, patchOffset, referenceObject, referenceOffset);
	}

	public bool IsSymbolDefined(string name)
	{
		var lockTimer = Stopwatch.StartNew();
		lock (SymbolLookup)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer, SymbolLookup, "MosaLinker.SymbolLookup");

			return SymbolLookup.ContainsKey(name);
		}
	}

	public LinkerSymbol GetSymbol(string name)
	{
		var lockTimer = Stopwatch.StartNew();
		lock (SymbolLookup)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer, SymbolLookup, "MosaLinker.SymbolLookup");

			if (!SymbolLookup.TryGetValue(name, out LinkerSymbol symbol))
			{
				symbol = new LinkerSymbol(name) { Compiler = Compiler };

				SymbolLookup.Add(name, symbol);
				Symbols.Add(symbol);
			}

			return symbol;
		}
	}

	public LinkerSymbol DefineSymbol(string name, SectionKind kind, uint alignment, uint size, byte[] data = null)
	{
		var aligned = alignment != 0 ? alignment : 1;

		var lockTimer = Stopwatch.StartNew();
		lock (SymbolLookup)
		{
			Compiler.LockMonitor.RecordLockWait(lockTimer, SymbolLookup, "MosaLinker.SymbolLookup");

			if (!SymbolLookup.TryGetValue(name, out LinkerSymbol symbol))
			{
				symbol = new LinkerSymbol(name, aligned, kind) { Compiler = Compiler };

				SymbolLookup.Add(name, symbol);
				Symbols.Add(symbol);
				symbol.IsExternalSymbol = false;
			}

			symbol.Alignment = aligned;
			symbol.SectionKind = kind;

			symbol.Stream = size == 0 ? new MemoryStream() : new MemoryStream((int)size);

			if (size != 0)
			{
				symbol.Stream.SetLength(size);
			}

			if (data != null)
			{
				symbol.SetData(data);
			}

			return symbol;
		}
	}

	public void SetFirst(LinkerSymbol symbol)
	{
		FirstSymbol = symbol;
	}

	public void FinalizeLayout()
	{
		LayoutObjectsAndSections();

		ApplyPatches();
	}

	private void LayoutObjectsAndSections()
	{
		var virtualAddress = MosaSettings.BaseAddress;

		// Sort the list --- helpful for debugging
		Symbols.Sort((y, x) => x.Name.CompareTo(y.Name));

		if (FirstSymbol != null)
		{
			Symbols.Remove(FirstSymbol);
			Symbols.Insert(0, FirstSymbol);
		}

		foreach (var section in SectionKinds)
		{
			var size = ResolveSymbolLocation(section, virtualAddress);

			var linkerSection = Sections[(int)section];

			linkerSection.VirtualAddress = virtualAddress;
			linkerSection.Size = size;

			size = Alignment.AlignUp(size, SectionAlignment);

			virtualAddress += size;
		}
	}

	private void ApplyPatches()
	{
		foreach (var symbol in Symbols)
		{
			if (symbol.IsReplaced)
				continue;

			foreach (var linkRequest in symbol.LinkRequests)
			{
				ApplyPatch(linkRequest);
			}
		}
	}

	private void ApplyPatch(LinkRequest linkRequest)
	{
		ulong value;

		if (linkRequest.LinkType == LinkType.Size)
		{
			value = linkRequest.ReferenceSymbol.Size;
		}
		else
		{
			if (linkRequest.ReferenceSymbol.VirtualAddress == 0)
			{
				if (Compiler.Architecture.GetElfMachineType(LinkerFormatType) == MachineType.RISCV && MosaSettings.EmitStaticRelocations && linkRequest.ReferenceSymbol.IsExternalSymbol)
					return;

				throw new CompilerException($"Linker: ReferenceSymbol not resolved: {linkRequest.ReferenceSymbol}; referenced by {linkRequest.PatchSymbol}");
			}

			if (linkRequest.PatchSymbol.VirtualAddress == 0)
				throw new CompilerException($"Linker: PatchSymbol not resolved: {linkRequest.PatchSymbol}");

			Debug.Assert(linkRequest.ReferenceSymbol.VirtualAddress != 0);
			Debug.Assert(linkRequest.PatchSymbol.VirtualAddress != 0);

			if (linkRequest.LinkType == LinkType.RelativeOffset24x4)
			{
				var displacement = (Int128)linkRequest.ReferenceSymbol.VirtualAddress + linkRequest.ReferenceOffset
					- linkRequest.PatchSymbol.VirtualAddress - linkRequest.PatchOffset - 8;
				if ((displacement & 3) != 0 || displacement < -(1L << 25) || displacement >= (1L << 25))
					throw new CompilerException("Linker: ARM32 branch displacement must be aligned and fit in a signed 24-bit word offset.");
				value = unchecked((ulong)(long)displacement);
			}
			else if (linkRequest.LinkType == LinkType.RelativeOffset26x4)
			{
				var displacement = (Int128)linkRequest.ReferenceSymbol.VirtualAddress + linkRequest.ReferenceOffset
					- linkRequest.PatchSymbol.VirtualAddress - linkRequest.PatchOffset;
				if ((displacement & 3) != 0 || displacement < -(Int128.One << 27) || displacement >= (Int128.One << 27))
					throw new CompilerException("Linker: ARM64 branch displacement must be aligned and fit in a signed 26-bit word offset.");
				value = unchecked((ulong)(long)displacement);
			}
			else if (linkRequest.LinkType is LinkType.RISCV64Branch or LinkType.RISCV64Jump or LinkType.RISCV64PCRelHi20 or LinkType.RISCV64PCRelLo12I or LinkType.RISCV64PCRelLo12S or LinkType.RISCV64Call)
			{
				var displacement = (Int128)linkRequest.ReferenceSymbol.VirtualAddress + linkRequest.ReferenceOffset
					- linkRequest.PatchSymbol.VirtualAddress - linkRequest.PatchOffset;
				if (displacement < long.MinValue || displacement > long.MaxValue)
					throw new CompilerException("Linker: RISC-V displacement exceeds the supported range.");
				ApplyRISCV64Patch(linkRequest, (long)displacement);
				return;
			}
			else
			{
				value = linkRequest.ReferenceSymbol.VirtualAddress + (ulong)linkRequest.ReferenceOffset;
				if (linkRequest.LinkType == LinkType.RelativeOffset)
				{
					// Change the absolute into a relative offset
					value -= linkRequest.PatchSymbol.VirtualAddress + (ulong)linkRequest.PatchOffset;
				}
			}
		}

		linkRequest.PatchSymbol.ApplyPatch(
			linkRequest.PatchOffset,
			value,
			linkRequest.PatchBitOffset,
			linkRequest.PatchBitSize,
			linkRequest.PatchValueShift,
			linkRequest.PatchContainerSize
		);
	}

	private void ApplyRISCV64Patch(LinkRequest linkRequest, long displacement)
	{
		var stream = linkRequest.PatchSymbol.Stream;
		stream.Position = linkRequest.PatchOffset;
		var instruction = (uint)stream.Read32();
		uint patched;

		switch (linkRequest.LinkType)
		{
			case LinkType.RISCV64Branch:
				patched = RISCV64Encoding.EncodeBranch(instruction, displacement);
				break;
			case LinkType.RISCV64Jump:
				patched = RISCV64Encoding.EncodeJump(instruction, displacement);
				break;
			case LinkType.RISCV64PCRelHi20:
				var upper = (displacement + 0x800) >> 12;
				if (upper < -0x80000 || upper > 0x7FFFF)
					throw new CompilerException("Linker: RISC-V PC-relative upper immediate is out of range.");
				patched = (instruction & 0x00000FFF) | (((uint)upper & 0xFFFFF) << 12);
				break;
			case LinkType.RISCV64PCRelLo12I:
			case LinkType.RISCV64PCRelLo12S:
				var highRequest = FindRISCV64HighRequest(linkRequest);
				if (highRequest.ReferenceSymbol.VirtualAddress == 0 && highRequest.ReferenceSymbol.IsExternalSymbol && MosaSettings.EmitStaticRelocations)
					return;

				var targetAddress = (Int128)highRequest.ReferenceSymbol.VirtualAddress + highRequest.ReferenceOffset;
				var highAddress = (Int128)highRequest.PatchSymbol.VirtualAddress + highRequest.PatchOffset;
				var targetDisplacement = targetAddress - highAddress;
				var highPart = (targetDisplacement + 0x800) >> 12;
				var lowPart = (long)(targetDisplacement - (highPart << 12));
				if (lowPart is < -2048 or > 2047)
					throw new CompilerException("Linker: RISC-V PC-relative low immediate is out of range.");
				if (linkRequest.LinkType == LinkType.RISCV64PCRelLo12I)
					patched = (instruction & 0x000FFFFF) | (((uint)lowPart & 0xFFF) << 20);
				else
					patched = (instruction & 0x01FFF07F) | (((uint)lowPart & 0x1F) << 7) | (((uint)lowPart & 0xFE0) << 20);
				break;
			case LinkType.RISCV64Call:
				var (upperInstruction, lowerInstruction) = RISCV64Encoding.EncodeCall(displacement);
				stream.Position = linkRequest.PatchOffset;
				stream.Write32(upperInstruction);
				stream.Write32(lowerInstruction);
				return;
			default:
				throw new CompilerException($"Linker: Unsupported RISC-V relocation {linkRequest.LinkType}.");
		}

		stream.Position = linkRequest.PatchOffset;
		stream.Write32(patched);
	}

	private LinkRequest FindRISCV64HighRequest(LinkRequest lowRequest)
	{
		foreach (var request in lowRequest.ReferenceSymbol.LinkRequests)
		{
			if (request.LinkType == LinkType.RISCV64PCRelHi20 && request.PatchSymbol == lowRequest.PatchSymbol &&
				request.PatchOffset == lowRequest.ReferenceOffset)
				return request;
		}
		throw new CompilerException($"Linker: Missing RISC-V HI20 relocation for local label {lowRequest.ReferenceSymbol.Name}+{lowRequest.ReferenceOffset}.");
	}

	private uint ResolveSymbolLocation(SectionKind section, ulong VirtualAddress)
	{
		uint position = 0;

		foreach (var symbol in Symbols)
		{
			if (symbol.IsReplaced)
				continue;

			if (symbol.SectionKind != section)
				continue;

			if (symbol.IsResolved)
				continue;

			if (symbol.Size == 0)
				continue;

			var alignedAddress = Alignment.AlignUp(VirtualAddress + position, symbol.Alignment);
			position = checked((uint)(alignedAddress - VirtualAddress));
			symbol.SectionOffset = position;
			symbol.VirtualAddress = VirtualAddress + position;

			position = checked(position + symbol.Size);
		}

		return position;
	}

	#region Cache Methods

	public LinkerSymbol GetConstantSymbol(double value)
	{
		return GetConstantSymbol(BitConverter.DoubleToInt64Bits(value));
	}

	public LinkerSymbol GetConstantSymbol(float value)
	{
		return GetConstantSymbol(BitConverter.SingleToInt32Bits(value));
	}

	public LinkerSymbol GetConstantSymbol(uint value)
	{
		var name = $"$c32${value:x}";

		var data = BitConverter.GetBytes(value);

		var symbol = DefineSymbol(name, SectionKind.ROData, 1, 4, data);

		return symbol;
	}

	public LinkerSymbol GetConstantSymbol(ulong value)
	{
		var name = $"$c64${value:x}";

		var data = BitConverter.GetBytes(value);

		var symbol = DefineSymbol(name, SectionKind.ROData, 1, 8, data);

		return symbol;
	}

	public LinkerSymbol GetConstantSymbol(int value)
	{
		return GetConstantSymbol((uint)value);
	}

	public LinkerSymbol GetConstantSymbol(long value)
	{
		return GetConstantSymbol((ulong)value);
	}

	#endregion Cache Methods
}
