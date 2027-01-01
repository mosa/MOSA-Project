// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.ARM64;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.BootMemory
{
	internal enum BootMemoryType { Available, Reserved, Kernel }

	internal static class BootMemoryMap
	{
		[ThreadStatic]
		internal static List<(ulong Start, ulong Size, BootMemoryType Type)> Entries;
		[ThreadStatic]
		internal static uint Capacity;
		[ThreadStatic]
		internal static ulong End;

		internal static uint MaximumEntries => Capacity;
		internal static uint GetBootMemoryMapEntryCount() => (uint)Entries.Count;
		internal static void SetMemoryMap(Pointer address, ulong size, BootMemoryType type) => Entries.Add((address.ToUInt64(), size, type));
		internal static void SetPhysicalMemoryEnd(Pointer address) => End = Math.Max(End, address.ToUInt64());
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class LimineMemoryMapImporterTests
	{
		private const ulong Map = 0x100;
		private const ulong Array = 0x200;
		private const ulong First = 0x300;
		private const ulong Second = 0x320;
		private const ulong Limit = 64UL * 1024 * 1024 * 1024;

		private static void SetUp()
		{
			Pointer.Memory = new byte[4096];
			BootMemoryMap.Entries = new();
			BootMemoryMap.Capacity = 170;
			BootMemoryMap.End = 0;
			new Pointer(Map).Store64(8, 2);
			new Pointer(Map).Store64(16, Array);
			new Pointer(Array).Store64(0, First);
			new Pointer(Array).Store64(8, Second);
			SetEntry(First, 0x1000, 0x4000, 0);
			SetEntry(Second, 0x5000, 0x2000, 5);
		}

		private static void SetEntry(ulong address, ulong start, ulong length, ulong type)
		{
			var entry = new Pointer(address);

			entry.Store64(0, start);
			entry.Store64(8, length);
			entry.Store64(16, type);
		}

		[Fact]
		public void ImportsAvailableAndReservedRanges()
		{
			SetUp();
			LimineMemoryMapImporter.Import(Map);

			Assert.Equal(new[] { (0x1000UL, 0x4000UL, BootMemoryType.Available), (0x5000UL, 0x2000UL, BootMemoryType.Reserved) }, BootMemoryMap.Entries);
			Assert.Equal(0x5000UL, BootMemoryMap.End);
		}

		[Fact]
		public void LeavesRoomForPlatformReservations()
		{
			SetUp();
			BootMemoryMap.Capacity = 5;

			Assert.Throws<InvalidOperationException>(() => LimineMemoryMapImporter.Import(Map));
			Assert.Empty(BootMemoryMap.Entries);

			BootMemoryMap.Capacity = 6;
			LimineMemoryMapImporter.Import(Map);
			Assert.Equal(2, BootMemoryMap.Entries.Count);
		}

		[Theory]
		[InlineData(0UL, 0UL)]
		[InlineData(ulong.MaxValue - 4095, 4096UL)]
		[InlineData(64UL * 1024 * 1024 * 1024, 4096UL)]
		public void InvalidAvailableRangesFailBeforeImport(ulong start, ulong length)
		{
			SetUp();
			SetEntry(Second, start, length, 0);

			Assert.Throws<InvalidOperationException>(() => LimineMemoryMapImporter.Import(Map));
			Assert.Empty(BootMemoryMap.Entries);
		}

		[Fact]
		public void ClipsReservedRangeAtAllocatorLimit()
		{
			SetUp();
			SetEntry(Second, Limit - 0x1000, 0x2000, 1);
			LimineMemoryMapImporter.Import(Map);

			Assert.Equal((Limit - 0x1000, 0x1000UL, BootMemoryType.Reserved), BootMemoryMap.Entries[1]);
			Assert.Equal(0x5000UL, BootMemoryMap.End);
		}

		[Theory]
		[InlineData(0UL)]
		[InlineData(1UL)]
		[InlineData(ulong.MaxValue - 7)]
		public void InvalidEntryPointerFailsBeforeImport(ulong address)
		{
			SetUp();
			new Pointer(Array).Store64(8, address);

			Assert.Throws<InvalidOperationException>(() => LimineMemoryMapImporter.Import(Map));
			Assert.Empty(BootMemoryMap.Entries);
		}
	}
}
