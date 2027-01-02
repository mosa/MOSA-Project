// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class KernelElfNotesTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void X86ArchitecturesRegisterNoteStageBeforeLayout(bool x64)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		var pipeline = new Pipeline<BaseCompilerStage>();
		pipeline.Add(new Mosa.Compiler.Framework.CompilerStages.TypeInitializerStage());
		pipeline.Add(new Mosa.Compiler.Framework.CompilerStages.LinkerLayoutStage());
		BaseArchitecture architecture = x64 ? new Mosa.Compiler.x64.Architecture() : new Mosa.Compiler.x86.Architecture();

		architecture.ExtendCompilerPipeline(pipeline, settings);

		var stages = pipeline.ToList();
		var note = stages.FindIndex(stage => stage is Mosa.Compiler.Framework.CompilerStages.X86ElfNoteStage);
		var layout = stages.FindIndex(stage => stage is Mosa.Compiler.Framework.CompilerStages.LinkerLayoutStage);
		Assert.True(note >= 0 && note < layout);
	}

	[Theory]
	[InlineData("Core2", "Core2", 2u)]
	[InlineData("Base", "Core2", 2u)]
	[InlineData("SandyBridge", "SandyBridge", 4u)]
	[InlineData("Haswell", "Haswell", 8u)]
	[InlineData("Modern", "Haswell", 8u)]
	public void X86NotesDescribeExactAndStandardGeneration(string configured, string expected, uint level)
	{
		foreach (var elf64 in new[] { false, true })
		{
			var image = Build(configured, elf64, false, 0x90);
			var property = Section(image, ".note.gnu.property");
			var mosa = Section(image, ".note.mosa");
			var id = Section(image, ".note.gnu.build-id");

			Assert.Equal(4u, U32(image, property));
			Assert.Equal(elf64 ? 16u : 12u, U32(image, property + 4));
			Assert.Equal(5u, U32(image, property + 8));
			Assert.Equal("GNU\0", Encoding.ASCII.GetString(image, property + 12, 4));
			Assert.Equal(0xc0008001u, U32(image, property + 16));
			Assert.Equal(4u, U32(image, property + 20));
			Assert.Equal(level, U32(image, property + 24));
			Assert.Equal(0, property % (elf64 ? 8 : 4));
			Assert.Equal(5u, U32(image, mosa));
			Assert.Equal(4u, U32(image, mosa + 4));
			Assert.Equal(0u, U32(image, mosa + 8));
			Assert.Equal("MOSA\0", Encoding.ASCII.GetString(image, mosa + 12, 5));
			Assert.Equal(1u, U32(image, mosa + 20));
			Assert.Equal(1u, U32(image, mosa + 32));
			Assert.Equal(expected, Encoding.ASCII.GetString(image, mosa + 44, expected.Length));
			Assert.Equal(3u, U32(image, id + 8));
			Assert.Equal(20u, U32(image, id + 4));
			var actualHash = image[(id + 16)..(id + 36)];
			Array.Clear(image, id + 16, 20);
			Assert.Equal(SHA1.HashData(image), actualHash);
		}
	}

	[Fact]
	public void BuildIdIsDeterministicAndChangesWithContents()
	{
		var first = Build("Core2", true, false, 0x90);
		var same = Build("Core2", true, false, 0x90);
		var changed = Build("Core2", true, false, 0x91);
		var firstId = Section(first, ".note.gnu.build-id") + 16;
		var sameId = Section(same, ".note.gnu.build-id") + 16;
		var changedId = Section(changed, ".note.gnu.build-id") + 16;

		Assert.Equal(first[firstId..(firstId + 20)], same[sameId..(sameId + 20)]);
		Assert.NotEqual(first[firstId..(firstId + 20)], changed[changedId..(changedId + 20)]);
	}

	[Fact]
	public void ArmHasOnlyBuildId()
	{
		var image = Build("Modern", false, true, 0x90);

		Assert.True(Section(image, ".note.gnu.build-id") >= 0);
		Assert.Equal(-1, Section(image, ".note.gnu.property"));
		Assert.Equal(-1, Section(image, ".note.mosa"));
	}

	private static byte[] Build(string generation, bool elf64, bool arm, byte content)
	{
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x400000;
		settings.LinkerFormat = elf64 ? "elf64" : "elf32";
		settings.CpuGeneration = generation;
		Set(compiler, "MosaSettings", settings);
		Set(compiler, "Architecture", arm ? new Mosa.Compiler.ARM32.Architecture() : new Mosa.Compiler.x64.Architecture());
		Set(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		Set(compiler, "Linker", linker);

		if (!arm)
		{
			var stage = new Mosa.Compiler.Framework.CompilerStages.X86ElfNoteStage();
			stage.ExecuteInitialization(compiler);
			stage.ExecuteFinalization();
		}

		linker.EntryPoint = linker.DefineSymbol("entry", SectionKind.Text, 4, 1, [content]);
		linker.FinalizeLayout();
		using var stream = new MemoryStream();
		linker.Emit(stream);
		return stream.ToArray();
	}

	private static void Set(Compiler compiler, string name, object value)
		=> typeof(Compiler).GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, value);

	private static int Section(byte[] image, string name)
	{
		var is64 = image[4] == 2;
		var table = (int)(is64 ? BitConverter.ToUInt64(image, 40) : U32(image, 32));
		var entrySize = BitConverter.ToUInt16(image, is64 ? 58 : 46);
		var count = BitConverter.ToUInt16(image, is64 ? 60 : 48);
		var stringsIndex = BitConverter.ToUInt16(image, is64 ? 62 : 50);
		var stringsHeader = table + stringsIndex * entrySize;
		var strings = (int)(is64 ? BitConverter.ToUInt64(image, stringsHeader + 24) : U32(image, stringsHeader + 16));

		for (var index = 0; index < count; index++)
		{
			var header = table + index * entrySize;
			var start = strings + (int)U32(image, header);
			var end = Array.IndexOf(image, (byte)0, start);

			if (Encoding.ASCII.GetString(image, start, end - start) != name)
				continue;

			Assert.Equal(7u, U32(image, header + 4));
			return (int)(is64 ? BitConverter.ToUInt64(image, header + 24) : U32(image, header + 16));
		}

		return -1;
	}

	private static uint U32(byte[] image, int offset) => BitConverter.ToUInt32(image, offset);
}
