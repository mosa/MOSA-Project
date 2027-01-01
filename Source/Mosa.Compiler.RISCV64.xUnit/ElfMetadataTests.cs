// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class ElfMetadataTests
{
	[Fact]
	public void MachineAndRelocationValues_MatchRISCV64ElfAbi()
	{
		Assert.Equal(243, (int)MachineType.RISCV);
		Assert.Equal(1u, (uint)RelocationType.R_RISCV_32);
		Assert.Equal(2u, (uint)RelocationType.R_RISCV_64);
		Assert.Equal(16u, (uint)RelocationType.R_RISCV_BRANCH);
		Assert.Equal(17u, (uint)RelocationType.R_RISCV_JAL);
		Assert.Equal(19u, (uint)RelocationType.R_RISCV_CALL_PLT);
		Assert.Equal(23u, (uint)RelocationType.R_RISCV_PCREL_HI20);
	}

	[Theory]
	[InlineData(LinkType.RISCV64Branch, RelocationType.R_RISCV_BRANCH)]
	[InlineData(LinkType.RISCV64Jump, RelocationType.R_RISCV_JAL)]
	[InlineData(LinkType.RISCV64Call, RelocationType.R_RISCV_CALL_PLT)]
	[InlineData(LinkType.RISCV64PCRelHi20, RelocationType.R_RISCV_PCREL_HI20)]
	public void ConvertType_MapsRISCVRequests(LinkType linkType, RelocationType expected)
	{
		Assert.Equal(expected, ConvertType(linkType));
	}

	[Fact]
	public void Elf64Output_UsesRISCVMachineAndRelaEntries()
	{
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x1000;
		settings.LinkerFormat = "elf64";
		settings.EmitStaticRelocations = true;
		settings.EmitSumbols = true;
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Architecture());
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var code = linker.DefineSymbol("code", SectionKind.Text, 4, 8, new byte[8]);
		linker.SetFirst(code);
		linker.EntryPoint = code;
		var external = linker.DefineSymbol("external", SectionKind.Text, 4, 4, new byte[4]);
		external.IsExternalSymbol = true;
		linker.Link(LinkType.RISCV64Call, code, 0, external, 0, 0, 32, 0, 64);
		linker.FinalizeLayout();
		using var stream = new MemoryStream();
		linker.Emit(stream);
		var bytes = stream.ToArray();

		Assert.Equal(0x7F, bytes[0]);
		Assert.Equal((byte)'E', bytes[1]);
		Assert.Equal((byte)'L', bytes[2]);
		Assert.Equal((byte)'F', bytes[3]);
		Assert.Equal(2, bytes[4]);
		Assert.Equal(1, bytes[5]);
		Assert.Equal(243, BitConverter.ToUInt16(bytes, 18));
		var sectionHeaders = BitConverter.ToUInt64(bytes, 40);
		var sectionSize = BitConverter.ToUInt16(bytes, 58);
		var sectionCount = BitConverter.ToUInt16(bytes, 60);
		var namesHeader = checked((int)(sectionHeaders + (ulong)(sectionCount - 1) * sectionSize));
		var namesOffset = BitConverter.ToUInt64(bytes, namesHeader + 24);
		var foundRela = false;
		for (var index = 0; index < sectionCount; index++)
		{
			var header = checked((int)(sectionHeaders + (ulong)index * sectionSize));
			var nameOffset = BitConverter.ToUInt32(bytes, header);
			var name = ReadCString(bytes, (int)(namesOffset + nameOffset));
			if (name != ".rela.text")
				continue;
			foundRela = true;
			Assert.Equal(4u, BitConverter.ToUInt32(bytes, (int)header + 4));
			var relocationOffset = BitConverter.ToUInt64(bytes, (int)header + 24);
			Assert.Equal(19u, BitConverter.ToUInt64(bytes, (int)relocationOffset + 8) & 0xFFFFFFFF);
		}
		Assert.True(foundRela);
	}

	[Theory]
	[InlineData(false, 24u)]
	[InlineData(true, 25u)]
	public void ExternalPairedAddress_UsesLocalAuipcLabelForLowRelocation(bool store, uint expectedLowRelocation)
	{
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x80200000;
		settings.LinkerFormat = "elf64";
		settings.EmitStaticRelocations = true;
		settings.EmitSumbols = true;
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Architecture());
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var code = linker.DefineSymbol("code", SectionKind.Text, 4, 0);
		linker.SetFirst(code);
		linker.EntryPoint = code;
		var target = linker.DefineSymbol("external", SectionKind.ROData, 4, 4, new byte[4]);
		target.IsExternalSymbol = true;
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		encoder.EmitRISCVAddress(Operand.CreateLabel("external", false), 0x00000517, store ? 0x00052023u : 0x00050513u, store);
		linker.FinalizeLayout();
		using var stream = new MemoryStream();
		linker.Emit(stream);
		var bytes = stream.ToArray();
		var sections = ReadSections(bytes);
		var symbols = sections.Single(section => section.Name == ".symtab");
		var strings = sections.Single(section => section.Name == ".strtab");
		var relocations = sections.Single(section => section.Name == ".rela.text");
		var symbolSize = 24;
		var localInfo = BitConverter.ToUInt32(bytes, symbols.Header + 44);
		Assert.Equal(2u, localInfo);
		Assert.Equal(0u, BitConverter.ToUInt32(bytes, symbols.Offset));
		Assert.Equal(0, bytes[symbols.Offset + symbolSize + 4] >> 4);
		Assert.Equal(code.VirtualAddress, BitConverter.ToUInt64(bytes, symbols.Offset + symbolSize + 8));
		Assert.Equal(1, BitConverter.ToUInt16(bytes, symbols.Offset + symbolSize + 6));
		var externalIndex = -1;
		var symbolCount = checked((int)(BitConverter.ToUInt64(bytes, symbols.Header + 32) / (ulong)symbolSize));
		for (var index = 2; index < symbolCount; index++)
		{
			var entry = symbols.Offset + index * symbolSize;
			var name = BitConverter.ToUInt32(bytes, entry);
			if (ReadCString(bytes, checked((int)(strings.Offset + name))) != "external")
				continue;
			externalIndex = index;
			Assert.Equal(0, BitConverter.ToUInt16(bytes, entry + 6));
		}
		Assert.True(externalIndex >= 2);

		Assert.Equal(2UL, BitConverter.ToUInt64(bytes, relocations.Header + 32) / 24);
		var high = relocations.Offset;
		var low = high + 24;
		Assert.Equal(code.VirtualAddress - 0x80200000, BitConverter.ToUInt64(bytes, high));
		Assert.Equal(23u, BitConverter.ToUInt32(bytes, high + 8));
		Assert.Equal((uint)externalIndex, BitConverter.ToUInt32(bytes, high + 12));
		Assert.Equal(0L, BitConverter.ToInt64(bytes, high + 16));
		Assert.Equal(code.VirtualAddress - 0x80200000 + 4, BitConverter.ToUInt64(bytes, low));
		Assert.Equal(expectedLowRelocation, BitConverter.ToUInt32(bytes, low + 8));
		Assert.Equal(1u, BitConverter.ToUInt32(bytes, low + 12));
		Assert.Equal(0L, BitConverter.ToInt64(bytes, low + 16));
	}

	[Fact]
	public void UndefinedExternalPairedAddress_EmitsShnUndefAndPreservesInstructions()
	{
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x80200000;
		settings.LinkerFormat = "elf64";
		settings.EmitStaticRelocations = true;
		settings.EmitSumbols = true;
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Architecture());
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var code = linker.DefineSymbol("code", SectionKind.Text, 4, 0);
		linker.SetFirst(code);
		linker.EntryPoint = code;
		var external = linker.GetSymbol("undefined");
		external.IsExternalSymbol = true;
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		encoder.EmitRISCVAddress(Operand.CreateLabel("undefined", false), 0x00000517, 0x00050513);
		linker.FinalizeLayout();
		Assert.Equal(0x00000517u, BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray(), 0));
		Assert.Equal(0x00050513u, BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray(), 4));
		using var stream = new MemoryStream();
		linker.Emit(stream);
		var bytes = stream.ToArray();
		var sections = ReadSections(bytes);
		var symbols = sections.Single(section => section.Name == ".symtab");
		var strings = sections.Single(section => section.Name == ".strtab");
		var symbolCount = checked((int)(BitConverter.ToUInt64(bytes, symbols.Header + 32) / 24));
		var found = false;
		for (var index = 1; index < symbolCount; index++)
		{
			var entry = symbols.Offset + index * 24;
			var name = ReadCString(bytes, checked((int)(strings.Offset + BitConverter.ToUInt32(bytes, entry))));
			if (name != "undefined")
				continue;
			found = true;
			Assert.Equal(0, BitConverter.ToUInt16(bytes, entry + 6));
			Assert.Equal(0UL, BitConverter.ToUInt64(bytes, entry + 8));
			Assert.Equal(0UL, BitConverter.ToUInt64(bytes, entry + 16));
		}
		Assert.True(found);
	}

	private static List<(string Name, int Header, int Offset)> ReadSections(byte[] bytes)
	{
		var result = new List<(string, int, int)>();
		var headers = checked((int)BitConverter.ToUInt64(bytes, 40));
		var size = BitConverter.ToUInt16(bytes, 58);
		var count = BitConverter.ToUInt16(bytes, 60);
		var namesHeader = headers + (count - 1) * size;
		var namesOffset = checked((int)BitConverter.ToUInt64(bytes, namesHeader + 24));
		for (var index = 0; index < count; index++)
		{
			var header = headers + index * size;
			var name = ReadCString(bytes, namesOffset + (int)BitConverter.ToUInt32(bytes, header));
			result.Add((name, header, checked((int)BitConverter.ToUInt64(bytes, header + 24))));
		}
		return result;
	}

	private static string ReadCString(byte[] bytes, int offset)
	{
		var end = offset;
		while (bytes[end] != 0)
			end++;
		return Encoding.ASCII.GetString(bytes, offset, end - offset);
	}

	private static RelocationType ConvertType(LinkType linkType)
	{
		var patch = (LinkerSymbol)RuntimeHelpers.GetUninitializedObject(typeof(LinkerSymbol));
		var reference = (LinkerSymbol)RuntimeHelpers.GetUninitializedObject(typeof(LinkerSymbol));
		var request = new LinkRequest(linkType, patch, 0, 0, 32, 0, reference, 0, 32);
		var method = typeof(ElfLinker).GetMethod("ConvertType", BindingFlags.Static | BindingFlags.NonPublic);
		return (RelocationType)method.Invoke(null, new object[] { MachineType.RISCV, request });
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}
}
