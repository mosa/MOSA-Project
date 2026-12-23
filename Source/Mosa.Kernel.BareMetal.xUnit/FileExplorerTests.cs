// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Reflection;
using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Keyboard;
using Mosa.FileSystem.FAT;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class FileExplorerTests
{
	[Fact]
	public void DetectsFat32FromBootFieldsWhenClusterCountIsSmall()
	{
		var disk = new Disk(32, 65000);
		var fat = new FatFileSystem(disk);
		Assert.True(fat.IsValid);
		Assert.Equal(FatType.FAT32, fat.FATType);
	}

	[Theory]
	[InlineData(12)]
	[InlineData(16)]
	[InlineData(32)]
	public void ReadsRootPagesAndChildMetadataWithoutWriting(int type)
	{
		var disk = new Disk(type);
		var root = disk.Root;
		disk.Entry(root, 0, "DOCS", 0x10, 3, 0);
		disk.Entry(root, 1, "README  TXT", 0x21, 4, 1234);
		disk.Entry(root, 2, "DELETED TXT", 0x20, 4, 0);
		disk.Block(root)[64] = 0xE5;
		disk.Entry(root, 3, "LONGNAME   ", 0x0F, 0, 0);
		disk.Entry(root, 4, "LABEL      ", 8, 0, 0);
		disk.Entry(root, 5, ".          ", 0x10, 2, 0);
		disk.Entry(root, 6, "..         ", 0x10, 0, 0);
		disk.Entry(root, 7, "LAST    BIN", 0x20, 5, 42);
		disk.Entry(disk.Cluster(3), 0, "CHILD   TXT", 0x20, 6, 77);
		var fat = new FatFileSystem(disk);
		Assert.True(fat.IsValid);
		Assert.Equal((FatType)type, fat.FATType);
		var first = fat.ReadDirectory(0, 0, 2, out var more);
		Assert.True(more);
		Assert.Equal(new[] { "DOCS", "README.TXT" }, Array.ConvertAll(first, e => e.Name));
		Assert.True(first[0].IsDirectory);
		Assert.Equal(1234u, first[1].Size);
		Assert.Equal((FatFileAttributes)0x21, first[1].Attributes);
		var last = fat.ReadDirectory(0, 2, 2, out more);
		Assert.False(more);
		Assert.Single(last);
		Assert.Equal("LAST.BIN", last[0].Name);
		Assert.Equal("CHILD.TXT", Assert.Single(fat.ReadDirectory(3, 0, 2, out more)).Name);
		Assert.False(more);
		Assert.Equal(0, disk.Writes);
	}

	[Theory]
	[InlineData(12)]
	[InlineData(16)]
	[InlineData(32)]
	public void PagesAcrossClustersAndRejectsCyclesAndBadLinks(int type)
	{
		var disk = new Disk(type);
		for (var i = 0; i < 16; i++) disk.Block(disk.Cluster(3))[i * 32] = 0xE5;
		disk.Entry(disk.Cluster(3), 15, "FIRST   TXT", 0x20, 5, 1);
		disk.Entry(disk.Cluster(4), 0, "SECOND  TXT", 0x20, 5, 2);
		disk.Link(3, 4);
		var fat = new FatFileSystem(disk);
		Assert.Equal("SECOND.TXT", Assert.Single(fat.ReadDirectory(3, 1, 1, out var more)).Name);
		Assert.False(more);
		for (var i = 0; i < 16; i++) disk.Block(disk.Cluster(4))[i * 32] = 0xE5;
		disk.Link(4, 3);
		Assert.Throws<InvalidOperationException>(() => fat.ReadDirectory(3, 0, 10, out _));
		disk.Link(4, 0);
		Assert.Throws<InvalidOperationException>(() => fat.ReadDirectory(3, 0, 10, out _));
		Assert.Equal(0, disk.Writes);
	}

	[Fact]
	public void RejectsReadFailuresBadArgumentsAndInvalidGeometry()
	{
		var disk = new Disk(12);
		var fat = new FatFileSystem(disk);
		disk.FailReads = true;
		Assert.Throws<InvalidOperationException>(() => fat.ReadDirectory(0, 0, 2, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => fat.ReadDirectory(0, -1, 2, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => fat.ReadDirectory(0, 0, 0, out _));
		disk.FailReads = false;
		disk.Block(0)[11] = 0;
		disk.Block(0)[12] = 4;
		fat = new FatFileSystem(disk);
		Assert.Throws<InvalidOperationException>(() => fat.ReadDirectory(0, 0, 2, out _));
		Assert.Equal(0, disk.Writes);
	}

	[Fact]
	public void ClientNavigatesPagesDirectoriesAndReportsReadOnlyFilesAndErrors()
	{
		var disk = new Disk(12);
		disk.Entry(disk.Root, 0, "DOCS", 0x10, 3, 0);
		disk.Entry(disk.Root, 1, "FILE    TXT", 0x20, 4, 100);
		disk.Entry(disk.Root, 2, "LAST    TXT", 0x20, 4, 200);
		disk.Entry(disk.Cluster(3), 0, "CHILD   TXT", 0x20, 4, 300);
		var app = new FileExplorerApp(new FatFileSystem(disk));
		var surface = new Surface(280, 128, 280);
		var glyphs = new GlyphCache(new Font());
		app.Render(surface, glyphs);
		app.KeyPressed(new Key { KeyType = KeyType.PageDown });
		Assert.Equal(1, Field<int>(app, "page"));
		app.Click(8, 120);
		Assert.Equal(0, Field<int>(app, "page"));
		app.KeyPressed(new Key { Character = '\n' });
		Assert.Equal(3u, Field<uint>(app, "cluster"));
		Assert.Equal("CHILD.TXT", Field<FatDirectoryEntry[]>(app, "entries")[0].Name);
		app.KeyPressed(new Key { Character = '\b' });
		Assert.Equal(0u, Field<uint>(app, "cluster"));
		app.KeyPressed(new Key { KeyType = KeyType.DownArrow });
		app.KeyPressed(new Key { Character = '\n' });
		Assert.Contains("Read-only", Field<string>(app, "status"));
		disk.FailReads = true;
		app.KeyPressed(new Key { KeyType = KeyType.F5 });
		Assert.Equal("Unable to read FAT directory.", Field<string>(app, "error"));
		app.Render(surface, glyphs);
		Assert.Equal(0xFF102030u, surface.GetPixel(279, 90));
		disk.FailReads = false;
		app.KeyPressed(new Key { KeyType = KeyType.F5 });
		Assert.Null(Field<string>(app, "error"));
		Assert.Equal(0, disk.Writes);
	}

	private static T Field<T>(FileExplorerApp app, string name) => (T)typeof(FileExplorerApp).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(app);

	private sealed class Font : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}

	private sealed class Disk : IPartitionDevice
	{
		private readonly Dictionary<uint, byte[]> blocks = new Dictionary<uint, byte[]>();
		private readonly int type;
		private readonly uint fatSectors;
		public int Writes;
		public bool FailReads;
		public ulong StartBlock => 0;
		public ulong BlockCount { get; }
		public uint BlockSize => 512;
		public bool CanWrite => false;
		public uint Root => type == 32 ? Cluster(2) : 1 + fatSectors;
		public uint Cluster(uint cluster) => 1 + fatSectors + (type == 32 ? 0u : 2u) + cluster - 2;

		public Disk(int type)
			: this(type, type == 12 ? 100u : type == 16 ? 5000u : 70000u)
		{
		}

		public Disk(int type, uint blockCount)
		{
			this.type = type;
			BlockCount = blockCount;
			fatSectors = type == 12 ? 1u : type == 16 ? 20u : 600u;
			var boot = Block(0);
			Set16(boot, 11, 512);
			boot[13] = 1;
			Set16(boot, 14, 1);
			boot[16] = 1;
			Set16(boot, 17, type == 32 ? 0u : 32u);
			if (type == 32)
			{
				Set32(boot, 32, blockCount);
				Set32(boot, 36, fatSectors);
				Set32(boot, 44, 2);
				boot[66] = 0x29;
			}
			else
			{
				Set16(boot, 19, blockCount);
				Set16(boot, 22, fatSectors);
				boot[38] = 0x29;
			}
			Set16(boot, 510, 0xAA55);
		}

		public byte[] Block(uint sector)
		{
			if (!blocks.TryGetValue(sector, out var block)) blocks.Add(sector, block = new byte[512]);
			return block;
		}

		public void Entry(uint sector, int index, string name, byte attributes, uint cluster, uint size)
		{
			var block = Block(sector);
			var at = index * 32;
			for (var i = 0; i < 11; i++) block[at + i] = (byte)(i < name.Length ? name[i] : ' ');
			block[at + 11] = attributes;
			Set16(block, at + 26, cluster & 0xFFFF);
			Set16(block, at + 20, cluster >> 16);
			Set32(block, at + 28, size);
		}

		public void Link(uint cluster, uint next)
		{
			var at = type == 12 ? cluster + cluster / 2 : cluster * (type == 16 ? 2u : 4u);
			var block = Block(1 + at / 512);
			var offset = (int)(at % 512);
			if (type == 32) Set32(block, offset, next);
			else if (type == 16) Set16(block, offset, next);
			else
			{
				var old = (uint)(block[offset] | block[offset + 1] << 8);
				Set16(block, offset, cluster % 2 == 0 ? (old & 0xF000) | next : (old & 15) | (next << 4));
			}
		}

		public byte[] ReadBlock(ulong block, uint count)
		{
			var result = new byte[count * 512];
			if (!ReadBlock(block, count, result)) throw new InvalidOperationException();
			return result;
		}

		public bool ReadBlock(ulong block, uint count, byte[] data)
		{
			if (FailReads || block + count > BlockCount) return false;
			for (var i = 0u; i < count; i++) Array.Copy(Block(checked((uint)(block + i))), 0, data, i * 512, 512);
			return true;
		}

		public bool WriteBlock(ulong block, uint count, byte[] data) { Writes++; return false; }
		private static void Set16(byte[] block, int at, uint value) { block[at] = (byte)value; block[at + 1] = (byte)(value >> 8); }
		private static void Set32(byte[] block, int at, uint value) { Set16(block, at, value); Set16(block, at + 2, value >> 16); }
	}
}
