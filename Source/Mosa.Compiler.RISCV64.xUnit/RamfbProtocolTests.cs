// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.RISCV64;
using Xunit;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class RamfbProtocolTests
{
	private struct FirmwareAccess : IRamfbFirmwareAccess
	{
		private readonly byte[] directory;
		private int position;

		internal FirmwareAccess(byte[] directory)
		{
			this.directory = directory;
			position = 0;
		}

		public void Select(ushort selector)
		{
			Assert.Equal(RamfbProtocol.FileDirectorySelector, selector);
			position = 0;
		}

		public bool TryReadData(out byte value)
		{
			value = 0;
			if (position >= directory.Length)
				return false;
			value = directory[position++];
			return true;
		}
	}

	[Fact]
	public void BigEndianFields_UseWireOrder()
	{
		Assert.Equal(0x1234, RamfbProtocol.ReadUInt16BigEndian(0x12, 0x34));
		Assert.Equal(0x89ABCDEFU, RamfbProtocol.ReadUInt32BigEndian(0x89, 0xAB, 0xCD, 0xEF));
		Assert.Equal(0x34325258U, RamfbProtocol.Xrgb8888);
	}

	[Fact]
	public void Directory_FindsRamfbUsingAssignedSelector()
	{
		var directory = CreateDirectory(("etc/other", 0x20, 7), ("etc/ramfb", 0x27, 28));
		var access = new FirmwareAccess(directory);
		Assert.True(RamfbDirectory.TryFind(ref access, true, out var selector, out var size));
		Assert.Equal(0x27, selector);
		Assert.Equal(28u, size);
	}

	[Fact]
	public void Directory_RejectsMissingMalformedAndWrongSizedRamfb()
	{
		Assert.False(TryFind(CreateDirectory(("etc/other", 0x20, 7))));
		Assert.False(TryFind(CreateDirectory(("etc/ramfb", 0x20, 27))));
		Assert.False(TryFind(CreateDirectory(("etc/ramfb", 0x19, 28))));
		Assert.False(TryFind(CreateDirectory(("etc/ramf", 0x20, 28))));
		Assert.False(TryFind(CreateDirectory(("etc/ramfbX", 0x20, 28))));
		Assert.False(TryFind(new byte[4]));
		var excessive = new byte[4];
		excessive[3] = 1;
		Assert.False(TryFind(excessive));
	}

	private static bool TryFind(byte[] directory)
	{
		var access = new FirmwareAccess(directory);
		return RamfbDirectory.TryFind(ref access, true, out _, out _);
	}

	[Fact]
	public void FramebufferGeometry_ChecksOverflowAndPageAlignment()
	{
		Assert.True(RamfbProtocol.TryGetFramebufferSize(640, 480, 2560, out var size));
		Assert.Equal(1228800u, size);
		Assert.Equal(1228800u, RamfbProtocol.AlignToPage(size));
		Assert.Equal(4096u, RamfbProtocol.AlignToPage(44));
		Assert.False(RamfbProtocol.TryGetFramebufferSize(0, 480, 0, out _));
		Assert.False(RamfbProtocol.TryGetFramebufferSize(640, 480, 2559, out _));
		Assert.False(RamfbProtocol.TryGetFramebufferSize(16384, 16384, uint.MaxValue, out _));
		Assert.Equal(0u, RamfbProtocol.AlignToPage(uint.MaxValue));
	}

	private static byte[] CreateDirectory(params (string Name, ushort Selector, uint Size)[] files)
	{
		var bytes = new byte[4 + files.Length * 64];
		Write32(bytes, 0, (uint)files.Length);
		for (var index = 0; index < files.Length; index++)
		{
			var offset = 4 + index * 64;
			Write32(bytes, offset, files[index].Size);
			bytes[offset + 4] = (byte)(files[index].Selector >> 8);
			bytes[offset + 5] = (byte)files[index].Selector;
			for (var character = 0; character < files[index].Name.Length; character++)
				bytes[offset + 8 + character] = (byte)files[index].Name[character];
		}
		return bytes;
	}

	private static void Write32(byte[] bytes, int offset, uint value)
	{
		bytes[offset] = (byte)(value >> 24);
		bytes[offset + 1] = (byte)(value >> 16);
		bytes[offset + 2] = (byte)(value >> 8);
		bytes[offset + 3] = (byte)value;
	}
}
