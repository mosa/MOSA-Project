// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class LimineFramebufferModesTests
{
	private static void Write64(int address, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Pointer.Memory.AsSpan(address, 8), value);

	private static void Initialize()
	{
		Pointer.Memory = new byte[0x10000];
		Write64(0x1000, 1);
		Write64(0x1008, 1);
		Write64(0x1010, 0x2000);
		Write64(0x2000, 0x3000);
		Write64(0x3040, 2);
		Write64(0x3048, 0x4000);
		Write64(0x4000, 0x5000);
		Write64(0x4008, 0x5100);
		Write64(0x5008, 1680);
		Write64(0x5010, 1050);
		Pointer.Memory[0x5018] = 32;
		Write64(0x5108, 800);
		Write64(0x5110, 600);
		Pointer.Memory[0x5118] = 16;
	}

	[Fact]
	public void ReadsRevisionOneModes()
	{
		Initialize();
		Assert.True(LimineFramebufferModes.TryGetFramebuffers(new Pointer(0x1000), out var framebuffers, out var framebufferCount));
		Assert.Equal(1UL, framebufferCount);
		Assert.True(LimineFramebufferModes.TryGetModes(framebuffers, 0, out var modes, out var modeCount));
		Assert.Equal(2UL, modeCount);
		Assert.True(LimineFramebufferModes.TryGetMode(modes, 0, out var width, out var height, out var bpp));
		Assert.Equal((1680UL, 1050UL, (ushort)32), (width, height, bpp));
		Assert.True(LimineFramebufferModes.TryGetMode(modes, 1, out width, out height, out bpp));
		Assert.Equal((800UL, 600UL, (ushort)16), (width, height, bpp));
	}

	[Fact]
	public void RejectsOldRevisionAndInvalidLists()
	{
		Initialize();
		Write64(0x1000, 0);
		Assert.False(LimineFramebufferModes.TryGetFramebuffers(new Pointer(0x1000), out _, out _));
		Write64(0x1000, 2);
		Write64(0x1008, 65);
		Assert.False(LimineFramebufferModes.TryGetFramebuffers(new Pointer(0x1000), out _, out _));
		Write64(0x1008, 1);
		Write64(0x1010, ulong.MaxValue - 7);
		Assert.False(LimineFramebufferModes.TryGetFramebuffers(new Pointer(0x1000), out _, out _));
		Write64(0x1010, 0x2000);
		Assert.True(LimineFramebufferModes.TryGetFramebuffers(new Pointer(0x1000), out var framebuffers, out _));
		Write64(0x3040, 4097);
		Assert.False(LimineFramebufferModes.TryGetModes(framebuffers, 0, out _, out _));
		Write64(0x3040, 1);
		Write64(0x3048, 0);
		Assert.False(LimineFramebufferModes.TryGetModes(framebuffers, 0, out _, out _));
		Write64(0x3040, 0);
		Assert.True(LimineFramebufferModes.TryGetModes(framebuffers, 0, out _, out var count));
		Assert.Equal(0UL, count);
	}

	[Fact]
	public void RejectsInvalidModeAndUnalignedFramebuffer()
	{
		Initialize();
		Write64(0x2000, 0x3001);
		Assert.False(LimineFramebufferModes.TryGetModes(new Pointer(0x2000), 0, out _, out _));
		Write64(0x4000, 0);
		Assert.False(LimineFramebufferModes.TryGetMode(new Pointer(0x4000), 0, out _, out _, out _));
		Write64(0x4000, 0x5000);
		Write64(0x5008, 0);
		Assert.False(LimineFramebufferModes.TryGetMode(new Pointer(0x4000), 0, out _, out _, out _));
	}
}
