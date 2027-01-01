// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using Mosa.Kernel.BareMetal.MultibootSpecification;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class MultibootV1Tests
{
	private const int Info = 0x1000;
	private const int Modules = 0x2000;
	private const int Map = 0x3000;
	private const int CommandLine = 0x4000;
	private const int Bootloader = 0x5000;
	private const int ModuleCommandLine = 0x6000;
	private const uint Memory = 1u << 0;
	private const uint CommandLineFlag = 1u << 2;
	private const uint ModulesFlag = 1u << 3;
	private const uint MapFlag = 1u << 6;
	private const uint BootloaderFlag = 1u << 9;
	private const uint FramebufferFlag = 1u << 12;

	[Fact]
	public void ParsesVariableSizedMapAndAllowsZeroModules()
	{
		var info = CreateInfo(ModulesFlag);
		Write32(Info + 20, 0);
		WriteMapRecord(0, 20, 0x100000, 0x4000000, 1);
		WriteMapRecord(24, 24, 0x8000000, 0x400, 2, 0x11223344);
		Write32(Info + 44, 52);

		Assert.Equal(2u, info.MemoryMapEntries);
		Assert.True(info.TryGetMemoryMap(out var map, out var length));
		Assert.Equal(new Pointer(Map), map);
		Assert.Equal(52u, length);
		Assert.True(info.TryGetMemoryMapEntry(1, out var second));
		Assert.Equal(24u, second.Size);
		Assert.Equal(0x8000000UL, second.BaseAddress);
		Assert.Equal(0x400UL, second.Length);
		Assert.Equal(2u, second.Type);
		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x40000));
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(19u)]
	[InlineData(25u)]
	public void RejectsMalformedMapRecordSizes(uint recordSize)
	{
		var info = CreateInfo(0);
		Write32(Map, recordSize);
		Write32(Info + 44, 24);
		Assert.Equal(0u, info.MemoryMapEntries);
		Assert.False(info.TryGetMemoryMap(out _, out _));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
	}

	[Fact]
	public void RejectsLaterOverlappingReservedEntryAndOverflowingAvailableEntry()
	{
		var info = CreateInfo(0);
		WriteMapRecord(24, 20, 0x2FC0000, 0x1000, 2);
		Write32(Info + 44, 48);
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));

		WriteMapRecord(0, 20, ulong.MaxValue - 0xFFF, 0x2000, 1);
		WriteMapRecord(24, 20, 0x8000000, 0x1000, 2);
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
	}

	[Fact]
	public void ReservesModulePayloadAndCommandLine()
	{
		var info = CreateInfo(ModulesFlag | CommandLineFlag | BootloaderFlag);
		Write32(Info + 20, 1);
		Write32(Modules, 0x800000);
		Write32(Modules + 4, 0x802000);
		Write32(Modules + 8, ModuleCommandLine);
		WriteString(CommandLine, "kernel");
		WriteString(Bootloader, "qemu");
		WriteString(ModuleCommandLine, "module");

		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x800000), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(Modules), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(ModuleCommandLine), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(CommandLine), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(Bootloader), 1));
	}

	[Fact]
	public void ReservesCheckedFramebufferExtent()
	{
		var info = CreateInfo(FramebufferFlag);
		Write64(Info + 88, 0xA0000);
		Write32(Info + 96, 0x500);
		Write32(Info + 104, 0x400);

		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0xA0000), 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x1DFFFF), 1));
		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0x1E0000), 1));

		Write32(Info + 104, uint.MaxValue);
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
	}

	[Fact]
	public void ReadsOnlyPresentGraphicsFramebufferResolution()
	{
		var info = CreateInfo(FramebufferFlag);
		Write32(Info + 100, 1920);
		Write32(Info + 104, 1080);
		Assert.True(info.TryGetFramebufferResolution(out var width, out var height));
		Assert.Equal(1920u, width);
		Assert.Equal(1080u, height);

		Pointer.Memory[Info + 109] = 2;
		Assert.False(info.TryGetFramebufferResolution(out _, out _));
		Pointer.Memory[Info + 109] = 3;
		Assert.False(info.TryGetFramebufferResolution(out _, out _));
		Pointer.Memory[Info + 109] = 1;
		Write32(Info + 100, 0);
		Assert.False(info.TryGetFramebufferResolution(out _, out _));
		info = CreateInfo(0);
		Assert.False(info.TryGetFramebufferResolution(out _, out _));
	}

	[Fact]
	public void RejectsUnterminatedBootString()
	{
		var info = CreateInfo(CommandLineFlag);
		var original = Pointer.Memory;
		Pointer.Memory = new byte[0x20000];
		Array.Copy(original, Pointer.Memory, original.Length);
		Write32(Info + 16, 0x10000);
		for (var index = 0x10000; index < Pointer.Memory.Length; index++)
			Pointer.Memory[index] = (byte)'x';

		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0x2FC0000), 0x1000));
	}

	[Fact]
	public void RangeChecksRejectZeroAndExtentsBeyondTargetPointerWidth()
	{
		var info = CreateInfo(0);
		WriteMapRecord(0, 20, 1, 0x100000000UL - 1, 1);

		Assert.False(info.IsRangeAvailableToKernel(Pointer.Zero, 1));
		Assert.False(info.IsRangeAvailableToKernel(new Pointer(0xFFFFF000), 0x2000));
		Assert.True(info.IsRangeAvailableToKernel(new Pointer(0xFFFFF000), 0x1000));
	}

	private static MultibootV1 CreateInfo(uint flags)
	{
		Pointer.Memory = new byte[0x8000];
		Write32(Info, flags | Memory | MapFlag);
		Write32(Info + 4, 640);
		Write32(Info + 8, 0xFF00);
		Write32(Info + 20, 0);
		Write32(Info + 24, Modules);
		Write32(Info + 44, 24);
		Write32(Info + 48, Map);
		Write32(Info + 16, CommandLine);
		Write32(Info + 64, Bootloader);
		WriteMapRecord(0, 20, 0x100000, 0x4000000, 1);
		return new MultibootV1(new Pointer(Info));
	}

	private static void WriteMapRecord(int offset, uint payloadSize, ulong address, ulong length, uint type, uint extra = 0)
	{
		var at = Map + offset;
		Write32(at, payloadSize);
		Write64(at + 4, address);
		Write64(at + 12, length);
		Write32(at + 20, type);
		if (payloadSize >= 24)
			Write32(at + 4 + 20, extra);
	}

	private static void WriteString(int at, string value)
	{
		for (var index = 0; index < value.Length; index++)
			Pointer.Memory[at + index] = (byte)value[index];
		Pointer.Memory[at + value.Length] = 0;
	}

	private static void Write32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Pointer.Memory.AsSpan(at), value);
	private static void Write64(int at, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Pointer.Memory.AsSpan(at), value);
}
