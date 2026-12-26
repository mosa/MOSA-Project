// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Platform;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class MultibootHeaderTests
{
	[Theory]
	[InlineData(false, 40u, 16, 32)]
	[InlineData(true, 64u, 40, 56)]
	public void MultibootV2Header_LengthIncludesAlignmentPaddingAndEndTag(bool video, uint expectedLength, int entryTagOffset, int endTagOffset)
	{
		var (header, entry) = WriteHeader(video);
		var bytes = ((MemoryStream)header.Stream).ToArray();
		var magic = Read32(bytes, 0);
		var architecture = Read32(bytes, 4);
		var headerLength = Read32(bytes, 8);
		var checksum = Read32(bytes, 12);

		Assert.Equal(0xE85250D6u, magic);
		Assert.Equal(0u, architecture);
		Assert.Equal(expectedLength, headerLength);
		Assert.Equal(0u, unchecked(magic + architecture + headerLength + checksum));
		Assert.True(headerLength <= bytes.Length);

		Assert.Equal(3, Read16(bytes, entryTagOffset));
		Assert.Equal(0, Read16(bytes, entryTagOffset + 2));
		Assert.Equal(12u, Read32(bytes, entryTagOffset + 4));
		Assert.Equal(entry.VirtualAddress, Read32(bytes, entryTagOffset + 8));

		Assert.Equal(0, Read16(bytes, endTagOffset));
		Assert.Equal(0, Read16(bytes, endTagOffset + 2));
		Assert.Equal(8u, Read32(bytes, endTagOffset + 4));
		Assert.Equal(headerLength, endTagOffset + 8u);

		AssertPaddingZero(bytes, entryTagOffset + 12, endTagOffset);
		if (video)
		{
			Assert.Equal(5, Read16(bytes, 16));
			Assert.Equal(0, Read16(bytes, 18));
			Assert.Equal(20u, Read32(bytes, 20));
			Assert.Equal(800u, Read32(bytes, 24));
			Assert.Equal(600u, Read32(bytes, 28));
			Assert.Equal(32u, Read32(bytes, 32));
			AssertPaddingZero(bytes, 36, entryTagOffset);
		}
	}

	[Theory]
	[InlineData("v1")]
	[InlineData("v2")]
	public void RepeatedFinalizationDoesNotAppendHeaderOrRelocation(string version)
	{
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x00400000;
		settings.LinkerFormat = "elf32";
		settings.MultibootVersion = version;
		SetCompilerProperty(compiler, "MosaSettings", settings);
		SetCompilerProperty(compiler, "Architecture", new Mosa.Compiler.x64.Architecture());
		SetCompilerProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		SetCompilerProperty(compiler, "Linker", linker);
		var stage = new TestMultibootStage();
		stage.ExecuteInitialization(compiler);
		var (header, entry) = stage.WriteHeader(version, finalize: true);
		var before = ((MemoryStream)header.Stream).ToArray();
		var patches = header.LinkRequests.Count;

		stage.FinalizeForTest();
		stage.FinalizeForTest();

		Assert.Equal(before, ((MemoryStream)header.Stream).ToArray());
		Assert.Equal(patches, header.LinkRequests.Count);
		Assert.Equal(entry, linker.EntryPoint);
	}

	private static (LinkerSymbol Header, LinkerSymbol Entry) WriteHeader(bool video)
	{
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x00400000;
		settings.LinkerFormat = "elf32";
		settings.MultibootVersion = "v2";
		settings.MultibootVideo = video;
		settings.MultibootVideoWidth = 800;
		settings.MultibootVideoHeight = 600;
		SetCompilerProperty(compiler, "MosaSettings", settings);
		SetCompilerProperty(compiler, "Architecture", new Mosa.Compiler.x64.Architecture());
		SetCompilerProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		SetCompilerProperty(compiler, "Linker", linker);

		var stage = new TestMultibootStage();
		stage.ExecuteInitialization(compiler);
		return stage.WriteHeader();
	}

	private static void SetCompilerProperty(Compiler compiler, string name, object value)
		=> typeof(Compiler).GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, value);

	private static void AssertPaddingZero(byte[] bytes, int start, int end)
	{
		for (var index = start; index < end; index++)
			Assert.Equal(0, bytes[index]);
	}

	private static ushort Read16(byte[] bytes, int offset) => BitConverter.ToUInt16(bytes, offset);
	private static uint Read32(byte[] bytes, int offset) => BitConverter.ToUInt32(bytes, offset);

	private sealed class TestMultibootStage : BaseMultibootStage
	{
		public (LinkerSymbol Header, LinkerSymbol Entry) WriteHeader()
			=> WriteHeader(MosaSettings.MultibootVersion, finalize: true);

		public (LinkerSymbol Header, LinkerSymbol Entry) WriteHeader(string version, bool finalize)
		{
			MultibootHeader = Linker.DefineSymbol("<$>mosa-multiboot-header", SectionKind.Text, 1, 0x30);
			var entry = Linker.DefineSymbol("entry", SectionKind.Text, 1, 4, new byte[4]);
			Linker.EntryPoint = entry;
			if (finalize)
			{
				FinalizeForTest();
				Linker.FinalizeLayout();
			}
			else
			{
				WriteMultibootHeader(entry);
			}
			return (MultibootHeader, entry);
		}

		public void FinalizeForTest() => Finalization();
	}
}
