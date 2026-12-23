// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Linker.Elf;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class Arm64ElfMetadataTests
{
	[Fact]
	public void AArch64MachineAndRelocationValues_MatchElfAbi()
	{
		Assert.Equal(183, (int)MachineType.AArch64);
		Assert.Equal(257u, (uint)RelocationType.R_AARCH64_ABS64);
		Assert.Equal(258u, (uint)RelocationType.R_AARCH64_ABS32);
		Assert.Equal(259u, (uint)RelocationType.R_AARCH64_ABS16);
		Assert.Equal(260u, (uint)RelocationType.R_AARCH64_PREL64);
		Assert.Equal(261u, (uint)RelocationType.R_AARCH64_PREL32);
		Assert.Equal(262u, (uint)RelocationType.R_AARCH64_PREL16);
		Assert.Equal(282u, (uint)RelocationType.R_AARCH64_JUMP26);
		Assert.Equal(283u, (uint)RelocationType.R_AARCH64_CALL26);
		Assert.Equal(typeof(uint), Enum.GetUnderlyingType(typeof(RelocationType)));
	}

	[Theory]
	[InlineData(LinkType.AbsoluteAddress, 16, RelocationType.R_AARCH64_ABS16)]
	[InlineData(LinkType.AbsoluteAddress, 32, RelocationType.R_AARCH64_ABS32)]
	[InlineData(LinkType.AbsoluteAddress, 64, RelocationType.R_AARCH64_ABS64)]
	[InlineData(LinkType.RelativeOffset, 16, RelocationType.R_AARCH64_PREL16)]
	[InlineData(LinkType.RelativeOffset, 32, RelocationType.R_AARCH64_PREL32)]
	[InlineData(LinkType.RelativeOffset, 64, RelocationType.R_AARCH64_PREL64)]
	public void ConvertType_MapsAArch64Requests(LinkType linkType, byte width, RelocationType expected)
	{
		var request = CreateRequest(linkType, width);

		Assert.Equal(expected, ConvertType(MachineType.AArch64, request));
	}

	[Fact]
	public void ConvertType_MapsEmitterBranchLayoutToCall26()
	{
		var request = CreateRequest(LinkType.RelativeOffset26x4, 26, bitOffset: 0, shift: 2, containerSize: 32);

		Assert.Equal(RelocationType.R_AARCH64_CALL26, ConvertType(MachineType.AArch64, request));
	}

	[Theory]
	[InlineData(LinkType.AbsoluteAddress, 8, 0, 0, 0)]
	[InlineData(LinkType.AbsoluteAddress, 26, 0, 0, 0)]
	[InlineData(LinkType.RelativeOffset, 8, 0, 0, 0)]
	[InlineData(LinkType.Size, 32, 0, 0, 0)]
	[InlineData(LinkType.AbsoluteAddress, 16, 5, 16, 32)]
	[InlineData(LinkType.RelativeOffset26x4, 26, 0, 0, 32)]
	[InlineData(LinkType.RelativeOffset26x4, 26, 0, 2, 0)]
	[InlineData(LinkType.RelativeOffset26x4, 26, 1, 2, 32)]
	[InlineData(LinkType.AbsoluteAddress, 16, 0, 16, 0)]
	public void ConvertType_RejectsUnsupportedAArch64Requests(LinkType linkType, byte width, byte bitOffset, byte shift, byte containerSize)
	{
		var request = CreateRequest(linkType, width, bitOffset, shift, containerSize);

		Assert.Throws<CompilerException>(() => ConvertType(MachineType.AArch64, request));
	}

	[Fact]
	public void ConvertType_PreservesExistingX86AndArmMappings()
	{
		Assert.Equal(RelocationType.R_386_32, ConvertType(MachineType.Intel386, CreateRequest(LinkType.AbsoluteAddress, 32)));
		Assert.Equal(RelocationType.R_386_PC32, ConvertType(MachineType.Intel386, CreateRequest(LinkType.RelativeOffset, 32)));
		Assert.Equal(RelocationType.R_ARM_ABS16, ConvertType(MachineType.ARM, CreateRequest(LinkType.AbsoluteAddress, 32)));
		Assert.Equal(RelocationType.R_ARM_PC24, ConvertType(MachineType.ARM, CreateRequest(LinkType.RelativeOffset, 32)));
		Assert.Equal(RelocationType.R_386_NONE, ConvertType(MachineType.x86_64, CreateRequest(LinkType.AbsoluteAddress, 64)));
	}

	[Fact]
	public void RelocationInfo_PacksFullWidthFields()
	{
		var entry = new RelocationEntry
		{
			Symbol = 0x12345,
			RelocationType = RelocationType.R_AARCH64_CALL26,
		};
		var addend = new RelocationAddendEntry
		{
			Symbol = 0x12345,
			RelocationType = RelocationType.R_AARCH64_CALL26,
		};

		Assert.Equal(0x1234500u | 283u, entry.Info32);
		Assert.Equal(0x1234500000000u | 283ul, entry.Info64);
		Assert.Equal(entry.Info32, addend.Info32);
		Assert.Equal(entry.Info64, addend.Info64);

		entry.Symbol = 0x123456;
		entry.RelocationType = RelocationType.R_386_32;
		addend.Symbol = entry.Symbol;
		addend.RelocationType = entry.RelocationType;
		Assert.Equal(0x12345601u, entry.Info32);
		Assert.Equal(entry.Info32, addend.Info32);
	}

	[Fact]
	public void RelocationEntries_WriteExpectedElf64Layout()
	{
		var entry = new RelocationEntry
		{
			Offset = 0x1122334455667788,
			Symbol = 4,
			RelocationType = RelocationType.R_AARCH64_CALL26,
		};
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		entry.Write(LinkerFormatType.Elf64, writer);
		var bytes = stream.ToArray();

		Assert.Equal(RelocationEntry.EntrySize64, (ushort)bytes.Length);
		Assert.Equal(0x1122334455667788ul, BitConverter.ToUInt64(bytes, 0));
		Assert.Equal(0x400000000u | 283ul, BitConverter.ToUInt64(bytes, 8));

		stream.SetLength(0);
		var addend = new RelocationAddendEntry
		{
			Offset = 0x1122334455667788,
			Symbol = 4,
			RelocationType = RelocationType.R_AARCH64_ABS64,
			Addend = 0x8877665544332211,
		};
		addend.Write(LinkerFormatType.Elf64, writer);
		bytes = stream.ToArray();

		Assert.Equal(RelocationAddendEntry.EntrySize64, (ushort)bytes.Length);
		Assert.Equal(0x1122334455667788ul, BitConverter.ToUInt64(bytes, 0));
		Assert.Equal(0x400000000u | 257ul, BitConverter.ToUInt64(bytes, 8));
		Assert.Equal(0x8877665544332211ul, BitConverter.ToUInt64(bytes, 16));
	}

	[Fact]
	public void SymbolEntry64_WritesCanonicalFieldOrderAndWidths()
	{
		var entry = new SymbolEntry
		{
			Name = 0x11223344,
			Value = 0x1122334455667788,
			Size = 0x8877665544332211,
			SymbolBinding = SymbolBinding.Global,
			SymbolType = SymbolType.Function,
			SymbolVisibility = SymbolVisibility.Default,
			SectionHeaderTableIndex = 0x1234,
		};
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);

		entry.Write(LinkerFormatType.Elf64, writer);
		var bytes = stream.ToArray();

		Assert.Equal(SymbolEntry.EntrySize64, (ushort)bytes.Length);
		Assert.Equal(0x11223344u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal((ushort)0x1234, BitConverter.ToUInt16(bytes, 6));
		Assert.Equal(0x1122334455667788ul, BitConverter.ToUInt64(bytes, 8));
		Assert.Equal(0x8877665544332211ul, BitConverter.ToUInt64(bytes, 16));
	}

	private static LinkRequest CreateRequest(LinkType linkType, byte width, byte bitOffset = 0, byte shift = 0, byte containerSize = 0)
	{
		var patch = (LinkerSymbol)RuntimeHelpers.GetUninitializedObject(typeof(LinkerSymbol));
		var reference = (LinkerSymbol)RuntimeHelpers.GetUninitializedObject(typeof(LinkerSymbol));
		return new LinkRequest(linkType, patch, 0, bitOffset, width, shift, reference, 0, containerSize);
	}

	private static RelocationType ConvertType(MachineType machineType, LinkRequest request)
	{
		var method = typeof(ElfLinker).GetMethod("ConvertType", BindingFlags.Static | BindingFlags.NonPublic);
		try
		{
			return (RelocationType)method.Invoke(null, new object[] { machineType, request });
		}
		catch (TargetInvocationException exception) when (exception.InnerException != null)
		{
			System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
			throw;
		}
	}
}
