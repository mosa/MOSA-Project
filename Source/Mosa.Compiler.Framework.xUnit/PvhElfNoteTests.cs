// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class PvhElfNoteTests
{
	[Fact]
	public void Elf64Note_HasCommonQemuAndLinuxLoaderLayout()
	{
		var linker = CreateLinker();
		var entry = linker.DefineSymbol("pvh-entry", SectionKind.Text, 16, 4, new byte[] { 0x90, 0x90, 0x90, 0xC3 });
		linker.EntryPoint = entry;
		var note = PvhElfNote.Define(linker, "$pvh-note", entry);
		linker.FinalizeLayout();

		using var image = new MemoryStream();
		linker.Emit(image);
		var bytes = image.ToArray();
		var programHeaderOffset = Read32(bytes, 32);
		var programHeaderCount = Read16(bytes, 56);
		var noteHeader = FindProgramHeader(bytes, programHeaderOffset, programHeaderCount, ProgramHeaderType.Note);

		Assert.True(noteHeader >= 0);
		Assert.Equal(4UL, Read64(bytes, noteHeader + 48));
		Assert.Equal(PvhElfNote.Elf64NoteSize, Read64(bytes, noteHeader + 32));
		Assert.Equal(PvhElfNote.Elf64NoteSize, Read64(bytes, noteHeader + 40));
		Assert.Equal(note.VirtualAddress, Read64(bytes, noteHeader + 16));
		Assert.Equal(note.VirtualAddress, Read64(bytes, noteHeader + 24));
		Assert.NotEqual(0UL, note.VirtualAddress);
		var noteOffset = checked((int)Read64(bytes, noteHeader + 8));
		AssertContainedInLoad(bytes, programHeaderOffset, programHeaderCount, noteOffset, PvhElfNote.Elf64NoteSize, note.VirtualAddress);
		Assert.Equal(PvhElfNote.NameSize, Read32(bytes, noteOffset));
		Assert.Equal(PvhElfNote.Elf64DescriptorSize, Read32(bytes, noteOffset + 4));
		Assert.Equal(PvhElfNote.Physical32EntryType, Read32(bytes, noteOffset + 8));
		Assert.Equal((byte)'X', bytes[noteOffset + 12]);
		Assert.Equal((byte)'e', bytes[noteOffset + 13]);
		Assert.Equal((byte)'n', bytes[noteOffset + 14]);
		Assert.Equal(0, bytes[noteOffset + 15]);
		Assert.Equal(entry.VirtualAddress, Read64(bytes, noteOffset + 16));
		Assert.True(entry.VirtualAddress < 0x100000000UL);
	}

	[Fact]
	public void NoteDefinition_RejectsElf32()
	{
		var linker = CreateLinker(LinkerFormatType.Elf32);
		var entry = linker.DefineSymbol("entry", SectionKind.Text, 1, 1);
		Assert.Throws<NotSupportedException>(() => PvhElfNote.Define(linker, "note", entry));
	}

	[Fact]
	public void NoteDefinition_RejectsDuplicateRegistration()
	{
		var linker = CreateLinker();
		var entry = linker.DefineSymbol("entry", SectionKind.Text, 1, 1);
		PvhElfNote.Define(linker, "first", entry);
		Assert.Throws<InvalidOperationException>(() => PvhElfNote.Define(linker, "second", entry));
	}

	[Fact]
	public void NoteEmission_RejectsPhysicalEntryAboveFourGiB()
	{
		var linker = CreateLinker(baseAddress: 0x100000000UL);
		var entry = linker.DefineSymbol("entry", SectionKind.Text, 1, 4, new byte[4]);
		PvhElfNote.Define(linker, "note", entry);
		linker.FinalizeLayout();

		using var image = new MemoryStream();
		Assert.Throws<CompilerException>(() => linker.Emit(image));
	}

	private static MosaLinker CreateLinker(LinkerFormatType format = LinkerFormatType.Elf64, ulong baseAddress = 0x00400000)
	{
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = baseAddress;
		settings.LinkerFormat = format == LinkerFormatType.Elf64 ? "elf64" : "elf32";
		SetCompilerProperty(compiler, "MosaSettings", settings);
		SetCompilerProperty(compiler, "Architecture", new Mosa.Compiler.x64.Architecture());
		SetCompilerProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		return new MosaLinker(compiler);
	}

	private static void SetCompilerProperty(Compiler compiler, string name, object value)
		=> typeof(Compiler).GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, value);

	private static int FindProgramHeader(byte[] bytes, uint offset, int count, ProgramHeaderType type)
	{
		for (var index = 0; index < count; index++)
		{
			var at = checked((int)(offset + index * 56));
			if (Read32(bytes, at) == (uint)type)
				return at;
		}
		return -1;
	}

	private static void AssertContainedInLoad(byte[] bytes, uint offset, int count, int noteOffset, uint noteSize, ulong noteAddress)
	{
		for (var index = 0; index < count; index++)
		{
			var at = checked((int)(offset + index * 56));
			if (Read32(bytes, at) != (uint)ProgramHeaderType.Load)
				continue;

			var fileOffset = Read64(bytes, at + 8);
			var virtualAddress = Read64(bytes, at + 16);
			var fileSize = Read64(bytes, at + 32);
			var memorySize = Read64(bytes, at + 40);
			if ((ulong)noteOffset >= fileOffset && (ulong)noteOffset + noteSize <= fileOffset + fileSize &&
				noteAddress >= virtualAddress && noteAddress + noteSize <= virtualAddress + memorySize)
				return;
		}

		Assert.Fail("The PVH note is not contained in a file-backed PT_LOAD segment");
	}

	private static ushort Read16(byte[] bytes, int offset) => BitConverter.ToUInt16(bytes, offset);
	private static uint Read32(byte[] bytes, int offset) => BitConverter.ToUInt32(bytes, offset);
	private static ulong Read64(byte[] bytes, int offset) => BitConverter.ToUInt64(bytes, offset);
}
