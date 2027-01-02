// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Compiler.Framework.Linker.Elf;

public static class KernelElfNotes
{
	public const int BuildIdDescriptorOffset = 16;
	public const int BuildIdLength = 20;

	public static LinkerSymbol DefineBuildId(MosaLinker linker)
	{
		var symbol = linker.DefineSymbol("$elf-build-id", SectionKind.ROData, 4, 36);
		var writer = new BinaryWriter(symbol.Stream);

		WriteNote(writer, "GNU", 3, new byte[BuildIdLength]);
		linker.RegisterElfNote(".note.gnu.build-id", symbol);
		return symbol;
	}

	public static void DefineX86Generation(MosaLinker linker, string generation)
	{
		var (name, level) = generation switch
		{
			"Core2" or "Base" => ("Core2", 2u),
			"SandyBridge" => ("SandyBridge", 4u),
			"Haswell" or "Modern" => ("Haswell", 8u),
			_ => throw new ArgumentException($"Invalid CPU generation '{generation}'.")
		};

		using var property = new MemoryStream();
		using (var writer = new BinaryWriter(property, Encoding.ASCII, leaveOpen: true))
		{
			writer.Write(0xc0008001u);
			writer.Write(4u);
			writer.Write(level);

			if (linker.LinkerFormatType == LinkerFormatType.Elf64)
				writer.Write(0u);
		}

		using var notes = new MemoryStream();
		using (var writer = new BinaryWriter(notes, Encoding.ASCII, leaveOpen: true))
		{
			WriteNote(writer, "MOSA", 0, [1, 0, 0, 0]);
			WriteNote(writer, "MOSA", 1, Encoding.ASCII.GetBytes(name));
		}

		Define(linker, "$elf-gnu-property", ".note.gnu.property", "GNU", 5, property.ToArray());
		var bytes = notes.ToArray();
		var symbol = linker.DefineSymbol("$elf-mosa-generation", SectionKind.ROData, 4, (uint)bytes.Length, bytes);
		linker.RegisterElfNote(".note.mosa", symbol);
	}

	private static void Define(MosaLinker linker, string symbolName, string sectionName, string owner, uint type, byte[] descriptor)
	{
		using var note = new MemoryStream();
		using (var writer = new BinaryWriter(note, Encoding.ASCII, leaveOpen: true))
			WriteNote(writer, owner, type, descriptor);

		var bytes = note.ToArray();
		var alignment = linker.LinkerFormatType == LinkerFormatType.Elf64 ? 8u : 4u;
		var symbol = linker.DefineSymbol(symbolName, SectionKind.ROData, alignment, (uint)bytes.Length, bytes);
		linker.RegisterElfNote(sectionName, symbol);
	}

	private static void WriteNote(BinaryWriter writer, string owner, uint type, byte[] descriptor)
	{
		var name = Encoding.ASCII.GetBytes(owner + "\0");
		writer.Write((uint)name.Length);
		writer.Write((uint)descriptor.Length);
		writer.Write(type);
		writer.Write(name);
		Pad(writer, name.Length);
		writer.Write(descriptor);
		Pad(writer, descriptor.Length);
	}

	private static void Pad(BinaryWriter writer, int length)
	{
		for (var index = length; (index & 3) != 0; index++)
			writer.Write((byte)0);
	}
}
