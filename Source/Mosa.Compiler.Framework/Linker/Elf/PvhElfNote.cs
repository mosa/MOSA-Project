// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Linker;

namespace Mosa.Compiler.Framework.Linker.Elf;

/// <summary>
/// Writes the Xen PVH physical 32-bit entry ELF note.
/// </summary>
public static class PvhElfNote
{
	public const uint Physical32EntryType = 18;
	public const uint NameSize = 4;
	public const uint Elf64DescriptorSize = 8;
	public const uint Elf64NoteSize = 24;
	internal const int Elf64EntryOffset = 16;

	/// <summary>
	/// Writes an ELF64 note accepted by QEMU and linux-loader. The descriptor is
	/// relocated to the loaded 32-bit entry symbol when the linker finalizes layout.
	/// </summary>
	public static LinkerSymbol Define(MosaLinker linker, string name, LinkerSymbol entryPoint)
	{
		if (linker == null)
			throw new System.ArgumentNullException(nameof(linker));
		if (entryPoint == null)
			throw new System.ArgumentNullException(nameof(entryPoint));
		if (linker.LinkerFormatType != LinkerFormatType.Elf64)
			throw new System.NotSupportedException("The common QEMU/Firecracker PVH note requires ELF64");

		var symbol = linker.DefineSymbol(name, SectionKind.ROData, 4, Elf64NoteSize);
		var writer = new System.IO.BinaryWriter(symbol.Stream);
		writer.Write(NameSize);
		writer.Write(Elf64DescriptorSize);
		writer.Write(Physical32EntryType);
		writer.Write((byte)'X');
		writer.Write((byte)'e');
		writer.Write((byte)'n');
		writer.Write((byte)0);
		linker.Link(LinkType.AbsoluteAddress, PatchType.I64, symbol, Elf64EntryOffset, entryPoint, 0);
		writer.Write(0UL);
		linker.RegisterElfNote(".note.Xen", symbol);
		return symbol;
	}
}
