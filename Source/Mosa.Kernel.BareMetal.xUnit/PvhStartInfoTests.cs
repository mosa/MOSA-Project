// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class PvhStartInfoTests
{
	private const int Info = 0x1000;
	private const int Modules = 0x2000;
	private const int CommandLine = 0x3000;
	private const int Rsdp = 0x4000;
	private const int Map = 0x5000;
	private const int ModuleCommandLine = 0x6000;

	[Fact]
	public void ReadsCanonicalStartInfoAndQemuMapWithEmptyTerminator()
	{
		var info = CreateInfo(mapEntries: 6);
		WriteMapEntry(0, 0, 0x9FC00, 1);
		WriteMapEntry(1, 0x9FC00, 0x400, 2);
		WriteMapEntry(2, 0xD0000, 0x20000, 4);
		WriteMapEntry(3, 0xF0000, 0x10000, 2);
		WriteMapEntry(4, 0x100000, 0x0FF00000, 1);
		// QEMU's PVH ROM includes an all-zero E820 terminator in the count.
		WriteMapEntry(5, 0, 0, 0);

		Assert.True(info.IsAvailable);
		Assert.Equal(1u, info.Version);
		Assert.Equal(1u, info.ModuleCount);
		Assert.Equal(new Pointer(Modules), info.ModuleList);
		Assert.Equal(new Pointer(CommandLine), info.CommandLine);
		Assert.Equal(new Pointer(Rsdp), info.Rsdp);
		Assert.Equal(new Pointer(Map), info.MemoryMap);
		Assert.Equal(6u, info.MemoryMapEntries);
		Assert.True(info.TryGetMemoryMapEntry(4, out var ram));
		Assert.Equal(0x100000UL, ram.Address);
		Assert.Equal(0x0FF00000UL, ram.Size);
		Assert.Equal(1u, ram.Type);
		Assert.True(info.TryGetMemoryMapEntry(5, out var empty));
		Assert.True(empty.IsEmpty);
		Assert.False(info.TryGetMemoryMapEntry(6, out _));
		Assert.True(info.TryGetModule(0, out var module));
		Assert.Equal(0x800000UL, module.Address);
		Assert.Equal(0x2000UL, module.Size);
		Assert.Equal(new Pointer(ModuleCommandLine), module.CommandLine);
	}

	[Theory]
	[InlineData(0, 0x336EC578u, 1u, 0u, true)]
	[InlineData(0, 0u, 1u, 0u, false)]
	[InlineData(4, 0x336EC578u, 0u, 0u, false)]
	[InlineData(4, 0x336EC578u, 2u, 0u, false)]
	[InlineData(52, 0x336EC578u, 1u, 1u, false)]
	public void ValidatesMagicVersionAndReservedField(int offset, uint magic, uint version, uint reserved, bool expected)
	{
		var info = CreateInfo();
		Write32(Info + offset, offset == 4 ? version : offset == 52 ? reserved : magic);
		Assert.Equal(expected, info.IsAvailable);
	}

	[Theory]
	[InlineData(1025u, 1u, false)]
	[InlineData(1u, 65537u, false)]
	[InlineData(0u, 1u, true)]
	[InlineData(1u, 0u, true)]
	public void ValidatesCountsAndRequiredListPointers(uint modules, uint maps, bool expected)
	{
		var info = CreateInfo(moduleCount: modules, mapEntries: maps);
		if (modules == 0)
			Write64(Info + 16, Modules);
		if (maps == 0)
			Write64(Info + 40, Map);
		Assert.Equal(expected, info.IsAvailable);
	}

	[Theory]
	[InlineData(16)]
	[InlineData(40)]
	public void RejectsNullListWhenCountIsNonzero(int offset)
	{
		var info = CreateInfo();
		Write64(Info + offset, 0);
		Assert.False(info.IsAvailable);
	}

	[Fact]
	public void AcceptsZeroCountsOnlyWithNullOptionalPointers()
	{
		var info = CreateInfo(moduleCount: 0, mapEntries: 0, includeOptionalPointers: false);
		Assert.True(info.IsAvailable);
		Assert.True(info.ModuleList.IsNull);
		Assert.True(info.MemoryMap.IsNull);
		Assert.False(info.TryGetModule(0, out _));
		Assert.False(info.TryGetMemoryMapEntry(0, out _));
	}

	[Fact]
	public void RejectsMalformedNonzeroMapEntriesAndAcceptsHigh64BitRanges()
	{
		var info = CreateInfo(moduleCount: 0, mapEntries: 3, includeOptionalPointers: false);
		Write64(Info + 40, Map);
		WriteMapEntry(0, 0x100000000UL, 0x1000, 1);
		WriteMapEntry(1, 0x2000, 0x1000, 1, reserved: 1);
		WriteMapEntry(2, ulong.MaxValue - 0xFFF, 0x2000, 1);

		Assert.True(info.IsAvailable);
		Assert.True(info.TryGetMemoryMapEntry(0, out var high));
		Assert.Equal(0x100000000UL, high.Address);
		Assert.False(info.TryGetMemoryMapEntry(1, out _));
		Assert.False(info.TryGetMemoryMapEntry(2, out _));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2000), 0x1000));
	}

	[Fact]
	public void RejectsInvalidModuleLayoutAndRangeOverflow()
	{
		var info = CreateInfo();
		Write64(Modules + 24, 1);
		Assert.False(info.IsAvailable);
		Write64(Modules + 24, 0);
		Write64(Modules, ulong.MaxValue - 0xFFF);
		Write64(Modules + 8, 0x2000);
		Assert.False(info.IsAvailable);
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x7000), ulong.MaxValue));
	}

	[Theory]
	[InlineData(16)]
	[InlineData(24)]
	[InlineData(32)]
	[InlineData(40)]
	public void RejectsMalformedOptionalPointersInsteadOfTreatingThemAsAbsent(int offset)
	{
		var info = CreateInfo();
		Assert.True(info.IsAvailable);
		Write64(Info + offset, 0x100000000UL);
		Assert.False(info.IsAvailable);
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2000), 0x1000));
	}

	[Fact]
	public void RejectsUnterminatedModuleCommandLine()
	{
		var info = CreateInfo();
		Assert.True(info.IsAvailable);
		var original = Pointer.Memory;
		Pointer.Memory = new byte[0x20000];
		Array.Copy(original, Pointer.Memory, original.Length);
		Write64(Modules + 16, 0x10000);
		for (var index = 0x10000; index < Pointer.Memory.Length; index++)
			Pointer.Memory[index] = (byte)'x';
		Assert.False(info.IsAvailable);
	}

	[Theory]
	[InlineData(0, 20u, true)]
	[InlineData(2, 36u, true)]
	[InlineData(2, 20u, false)]
	[InlineData(2, 4097u, false)]
	public void ValidatesRsdpRevisionLengthAndChecksum(byte revision, uint length, bool expected)
	{
		var info = CreateInfo(moduleCount: 0, mapEntries: 1);
		WriteRsdp(revision, length, validChecksum: true);
		Assert.Equal(expected, info.IsAvailable);
		if (expected)
		{
			Pointer.Memory[Rsdp + 5]++;
			Assert.False(info.IsAvailable);
		}
	}

	[Fact]
	public void RejectsExtendedRsdpWhenFullHeaderExceedsAddressSpace()
	{
		var address = BootPhysicalRange.X86AddressSpaceSize - 20;
		Assert.True(BootPhysicalRange.IsValid(address, 20));
		Assert.False(BootPhysicalRange.IsValid(address, 36));
	}

	[Fact]
	public void RangeChecksRejectLaterOverlappingReservedEntry()
	{
		var info = CreateInfo(moduleCount: 0, mapEntries: 2, includeOptionalPointers: false);
		Write64(Info + 40, Map);
		WriteMapEntry(0, 0x100000, 0x4000000, 1);
		WriteMapEntry(1, 0x2FC0000, 0x1000, 2);
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
		WriteMapEntry(1, 0x8000000, 0x1000, 2);
		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
	}

	[Fact]
	public void RangeChecksRejectBootOwnedOverlapsAndRequireAvailableMemory()
	{
		var info = CreateInfo(moduleCount: 0, mapEntries: 1, includeOptionalPointers: false);
		Write64(Info + 40, Map);
		WriteMapEntry(0, 0x100000, 0x4000000, 1);

		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x40000));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(Info), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(Map), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(Rsdp), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(CommandLine), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x80000), 0x1000));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0));
	}

	[Fact]
	public void RangeChecksRejectZeroAndExtentsBeyondTargetPointerWidth()
	{
		var info = CreateInfo(moduleCount: 0, mapEntries: 1, includeOptionalPointers: false);
		Write64(Info + 40, Map);
		WriteMapEntry(0, 1, 0x100000000UL - 1, 1);

		Assert.False(info.IsRangeAvailableToKernel(Pointer.Zero, 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0xFFFFF000), 0x2000));
		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0xFFFFF000), 0x1000));
	}

	[Fact]
	public void InvalidStructureScalarAccessorsReturnZeroWithoutReadingFields()
	{
		var info = CreateInfo();
		Write32(Info, 0);

		Assert.False(info.IsAvailable);
		Assert.Equal(0u, info.Version);
		Assert.Equal(0u, info.Flags);
		Assert.Equal(0u, info.ModuleCount);
		Assert.Equal(0u, info.MemoryMapEntries);
		Assert.True(info.ModuleList.IsNull);
		Assert.True(info.CommandLine.IsNull);
		Assert.True(info.Rsdp.IsNull);
		Assert.True(info.MemoryMap.IsNull);
	}

	private static PvhStartInfo CreateInfo(uint moduleCount = 1, uint mapEntries = 1, bool includeOptionalPointers = true)
	{
		Pointer.Memory = new byte[0x8000];
		Write32(Info, PvhStartInfo.Magic);
		Write32(Info + 4, PvhStartInfo.SupportedVersion);
		Write32(Info + 12, moduleCount);
		Write32(Info + 48, mapEntries);
		if (includeOptionalPointers)
		{
			Write64(Info + 16, Modules);
			Write64(Info + 24, CommandLine);
			Write64(Info + 32, Rsdp);
			Write64(Info + 40, Map);
			Write64(Modules, 0x800000);
			Write64(Modules + 8, 0x2000);
			Write64(Modules + 16, ModuleCommandLine);
			Pointer.Memory[CommandLine] = (byte)'x';
			Pointer.Memory[CommandLine + 1] = 0;
			Pointer.Memory[ModuleCommandLine] = (byte)'m';
			Pointer.Memory[ModuleCommandLine + 1] = 0;
			WriteRsdp(0, 20, validChecksum: true);
		}
		return new PvhStartInfo(new Pointer(Info));
	}

	private static void WriteRsdp(byte revision, uint length, bool validChecksum)
	{
		Array.Clear(Pointer.Memory, Rsdp, 0x1000);
		Pointer.Memory[Rsdp] = (byte)'R';
		Pointer.Memory[Rsdp + 1] = (byte)'S';
		Pointer.Memory[Rsdp + 2] = (byte)'D';
		Pointer.Memory[Rsdp + 3] = (byte)' ';
		Pointer.Memory[Rsdp + 4] = (byte)'P';
		Pointer.Memory[Rsdp + 5] = (byte)'T';
		Pointer.Memory[Rsdp + 6] = (byte)'R';
		Pointer.Memory[Rsdp + 7] = (byte)' ';
		Pointer.Memory[Rsdp + 15] = revision;
		if (revision >= 2)
			Write32(Rsdp + 20, length);
		if (!validChecksum)
			return;
		var legacySum = 0u;
		for (var index = 0; index < 20; index++)
			legacySum += Pointer.Memory[Rsdp + index];
		Pointer.Memory[Rsdp + 8] = (byte)(0x100 - (legacySum & 0xFF));
		if (revision < 2)
			return;
		var extendedSum = 0u;
		for (var index = 0; index < length && Rsdp + index < Pointer.Memory.Length; index++)
			extendedSum += Pointer.Memory[Rsdp + index];
		Pointer.Memory[Rsdp + 32] = (byte)(0x100 - (extendedSum & 0xFF));
	}

	private static void WriteMapEntry(uint index, ulong address, ulong size, uint type, uint reserved = 0)
	{
		var at = Map + (int)(index * PvhStartInfo.MemoryMapEntrySize);
		Write64(at, address);
		Write64(at + 8, size);
		Write32(at + 16, type);
		Write32(at + 20, reserved);
	}

	private static void Write32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Pointer.Memory.AsSpan(at), value);
	private static void Write64(int at, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Pointer.Memory.AsSpan(at), value);
}
