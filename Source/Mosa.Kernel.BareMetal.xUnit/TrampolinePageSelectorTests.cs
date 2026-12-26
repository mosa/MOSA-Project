// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using Mosa.Kernel.BareMetal.MultibootSpecification;
using Mosa.Kernel.BareMetal.x86;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Runtime
{
	// Host-side byte-addressed memory substitute for the kernel's Pointer type.
	public readonly struct Pointer
	{
		[ThreadStatic]
		internal static byte[] Memory;
		[ThreadStatic]
		internal static bool SimulatePendingIpiOnWrite;
		[ThreadStatic]
		internal static Action<ulong, ulong, int> ObserveWrite;
		[ThreadStatic]
		internal static Func<ulong, uint, uint> TransformRead32;
		private readonly ulong address;

		internal Pointer(int address) => this.address = (uint)address;
		internal Pointer(uint address) => this.address = address;
		internal Pointer(ulong address) => this.address = address;
		internal static Pointer Zero => new(0);
		internal static int Size => 4;
		internal bool IsNull => address == 0;
		internal ulong ToUInt64() => address;
		internal uint ToUInt32() => checked((uint)address);
		internal byte Load8(int offset = 0) => Memory[checked((int)address + offset)];
		internal byte Load8(uint offset) => Load8(checked((int)offset));
		internal ushort Load16(uint offset) => BinaryPrimitives.ReadUInt16LittleEndian(Memory.AsSpan(checked((int)address + (int)offset)));
		internal uint Load32(int offset = 0)
		{
			var value = BinaryPrimitives.ReadUInt32LittleEndian(Memory.AsSpan(checked((int)address + offset)));
			return TransformRead32 == null ? value : TransformRead32(address + (uint)offset, value);
		}
		internal uint Load32(uint offset) => Load32(checked((int)offset));
		internal ulong Load64(int offset = 0) => BinaryPrimitives.ReadUInt64LittleEndian(Memory.AsSpan(checked((int)address + offset)));
		internal Pointer LoadPointer() => new(Load32());
		internal Pointer LoadPointer(int offset) => new(Load32(offset));
		internal void StorePointer(Pointer value) => Store32(0, value.ToUInt32());
		internal void Store8(uint offset, byte value)
		{
			ObserveWrite?.Invoke(address + offset, value, 1);
			Memory[checked((int)address + (int)offset)] = value;
		}
		internal void Store16(uint offset, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(Memory.AsSpan(checked((int)address + (int)offset)), value);
		internal void Store64(uint offset, ulong value)
		{
			ObserveWrite?.Invoke(address + offset, value, 8);
			BinaryPrimitives.WriteUInt64LittleEndian(Memory.AsSpan(checked((int)address + (int)offset)), value);
		}
		internal void Store32(uint value) => Store32(0, value);
		internal void Store32(int offset, uint value) => Store32(checked((uint)offset), value);
		internal void Store32(uint offset, uint value)
		{
			if (SimulatePendingIpiOnWrite && address == 0x10000 && offset == 0x300)
				value |= 1u << 12;
			ObserveWrite?.Invoke(address + offset, value, 4);
			BinaryPrimitives.WriteUInt32LittleEndian(Memory.AsSpan(checked((int)address + (int)offset)), value);
		}
		public override bool Equals(object obj) => obj is Pointer other && address == other.address;
		public override int GetHashCode() => address.GetHashCode();
		public static bool operator ==(Pointer left, Pointer right) => left.address == right.address;
		public static bool operator !=(Pointer left, Pointer right) => left.address != right.address;
		public static bool operator <(Pointer left, Pointer right) => left.address < right.address;
		public static bool operator >(Pointer left, Pointer right) => left.address > right.address;
		public static bool operator <=(Pointer left, Pointer right) => left.address <= right.address;
		public static bool operator >=(Pointer left, Pointer right) => left.address >= right.address;
		public static Pointer operator +(Pointer pointer, uint offset) => new(pointer.address + offset);
		public static Pointer operator +(Pointer pointer, int offset) => new(pointer.address + (uint)offset);
		public static Pointer operator +(Pointer pointer, long offset) => new(pointer.address + (ulong)offset);
	}
}

namespace Mosa.Kernel.BareMetal.MultibootSpecification
{
	public readonly struct MultibootV2MemoryMapEntry
	{
		internal MultibootV2MemoryMapEntry(Pointer pointer) { }
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class TrampolinePageSelectorTests
	{
		private const int Info = 0x200000;
		private const int MapTag = Info + 8;
		private const int FirstEntry = MapTag + 16;
		private const int EntrySize = 24;

		private static MultibootV2 CreateInfo(params (ulong Start, ulong Length, uint Type)[] entries)
		{
			Pointer.Memory = new byte[Info + 4096];
			Write32(MapTag, 6);
			Write32(MapTag + 4, (uint)(16 + entries.Length * EntrySize));
			Write32(MapTag + 8, EntrySize);
			for (var index = 0; index < entries.Length; index++)
			{
				var entry = FirstEntry + index * EntrySize;
				Write64(entry, entries[index].Start);
				Write64(entry + 8, entries[index].Length);
				Write32(entry + 16, entries[index].Type);
			}
			var end = FirstEntry + entries.Length * EntrySize;
			Write32(end + 4, 8);
			Write32(Info, (uint)(end + 8 - Info));
			return new MultibootV2(new Pointer(Info));
		}

		private static MultibootV2 CreateBootloaderInfo(string name, bool terminate = true)
		{
			Pointer.Memory = new byte[Info + 4096];
			var byteCount = name.Length + (terminate ? 1 : 0);
			var tagSize = 8 + byteCount;
			var endTag = Info + 8 + ((tagSize + 7) & ~7);
			Write32(Info + 8, 2);
			Write32(Info + 12, (uint)tagSize);
			for (var index = 0; index < name.Length; index++)
				Pointer.Memory[Info + 16 + index] = (byte)name[index];
			Write32(endTag, 0);
			Write32(endTag + 4, 8);
			Write32(Info, (uint)(endTag + 8 - Info));
			return new MultibootV2(new Pointer(Info));
		}

		private static void Write32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Pointer.Memory.AsSpan(at), value);
		private static void Write64(int at, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Pointer.Memory.AsSpan(at), value);
		private static bool Select(MultibootV2 info, out Pointer page, uint stack = 0x2FFF8, ushort memory = 639, ushort ebda = 0x9FC0)
			=> TrampolinePageSelector.TryFind(info, new Pointer(stack), memory, ebda, out page);

		[Theory]
		[InlineData("Limine 8.7.0", true)]
		[InlineData("Limine test-build", true)]
		[InlineData("Limine", false)]
		[InlineData("limine 8.7.0", false)]
		[InlineData("GRUB 2.06", false)]
		public void RecognizesOnlyValidLimineBootloaderNames(string name, bool expected)
		{
			Assert.Equal(expected, CreateBootloaderInfo(name).IsLimineBootloader());
		}

		[Fact]
		public void RejectsUnterminatedLimineBootloaderName()
		{
			Assert.False(CreateBootloaderInfo("Limine 8.7.0", terminate: false).IsLimineBootloader());
		}

		[Theory]
		[InlineData(0u, 13u, true)]
		[InlineData(313u, 13u, true)]
		[InlineData(314u, 13u, false)]
		[InlineData(315u, 13u, false)]
		[InlineData(0u, 0u, false)]
		[InlineData(0u, 4093u, false)]
		public void ReservationRequiresSpaceForACompleteEntry(uint count, uint entrySize, bool expected)
		{
			Assert.Equal(expected, TrampolinePageSelector.HasReservationCapacity(count, entrySize));
		}

		[Theory]
		[InlineData(0x9E000u, 0x9E000u, 0x9E000u, true, false)]
		[InlineData(0x9E000u, 0x9E000u, 0x9D000u, true, true)]
		[InlineData(0x9E000u, 0x9E000u, 0x9E000u, false, true)]
		[InlineData(0x9E000u, 0x9D000u, 0x9E000u, true, true)]
		[InlineData(0x9E000u, 0x9D000u, 0x9E000u, false, false)]
		[InlineData(0x9E000u, 0x9D000u, 0x9C000u, true, false)]
		[InlineData(0u, 0u, 0u, true, false)]
		public void ProtectsReservedIdentityMappings(uint candidate, uint virtualPage, uint physicalPage, bool present, bool conflict)
		{
			Assert.Equal(conflict, TrampolinePageSelector.IsProtectedMappingConflict(candidate, virtualPage, physicalPage, present));
		}

		[Fact]
		public void SelectsHighestAvailablePageBelowEbda()
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			Assert.True(Select(info, out var page));
			Assert.Equal(0x9E000UL, page.ToUInt64());
		}

		[Fact]
		public void SelectsDistinctPagesBelowPreviousCandidate()
		{
			var info = CreateInfo((0, 0x9FC00, 1), (0x9D800, 1, 2));
			Assert.True(Select(info, out var first));
			Assert.Equal(0x9E000u, first.ToUInt32());
			Assert.True(TrampolinePageSelector.TryFindBelow(info, new Pointer(0x2FFF8), 639, 0x9FC0, first.ToUInt32(), out var second));
			Assert.Equal(0x9C000u, second.ToUInt32());
			Assert.True(TrampolinePageSelector.TryFindBelow(info, new Pointer(0x2FFF8), 639, 0x9FC0, second.ToUInt32(), out var third));
			Assert.Equal(0x9B000u, third.ToUInt32());
		}

		[Theory]
		[InlineData(0u)]
		[InlineData(0x10000u)]
		[InlineData(0x30000u)]
		[InlineData(0x30FFFu)]
		public void ExclusiveUpperBoundDoesNotReturnOverlappingOrLowerStackPages(uint upperBound)
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			Assert.False(TrampolinePageSelector.TryFindBelow(info, new Pointer(0x2FFF8), 639, 0x9FC0, upperBound, out var page));
			Assert.True(page.IsNull);
		}

		[Fact]
		public void UnalignedUpperBoundExcludesPartiallyCoveredPage()
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			Assert.True(TrampolinePageSelector.TryFindBelow(info, new Pointer(0x2FFF8), 639, 0x9FC0, 0x9DFFF, out var page));
			Assert.Equal(0x9C000u, page.ToUInt32());
		}

		[Theory]
		[InlineData(0x9CFF8u, 0x9E000u, 0x9D000u)]
		[InlineData(0x9CFF9u, 0x9E000u, 0u)]
		[InlineData(0x9CFFFu, 0x9E000u, 0u)]
		[InlineData(0x9CFFFu, 0x9F000u, 0x9E000u)]
		[InlineData(0x9D000u, 0x9F000u, 0x9E000u)]
		[InlineData(0xFFFFFFFCu, 0x9F000u, 0u)]
		public void ExcludesBothBootstrapSentinelWords(uint stack, uint upperBound, uint expected)
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			var found = TrampolinePageSelector.TryFindBelow(info, new Pointer(stack), 639, 0x9FC0, upperBound, out var page);
			Assert.Equal(expected != 0, found);
			Assert.Equal(expected, page.ToUInt32());
		}

		[Theory]
		[InlineData(0, 639, 0x9FC0)]
		[InlineData(0x9E000, 639, 0x9FC0)]
		[InlineData(0x2FFF8, 64, 0x9FC0)]
		[InlineData(0x2FFF8, 639, 0x100)]
		[InlineData(0x2FFF8, 639, 0xA001)]
		public void InvalidBoundsReturnNoCandidate(uint stack, ushort memory, ushort ebda)
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			Assert.False(Select(info, out var page, stack, memory, ebda));
			Assert.True(page.IsNull);
		}

		[Fact]
		public void RejectsOverlappingEntriesAndFallsBackToNextPage()
		{
			var info = CreateInfo((0, 0x9FC00, 1), (0x9E800, 1, 2));
			Assert.True(Select(info, out var page));
			Assert.Equal(0x9D000UL, page.ToUInt64());
		}

		[Fact]
		public void SkipsMultibootInformationPage()
		{
			CreateInfo((0, 0x9FC00, 1));
			var length = BinaryPrimitives.ReadUInt32LittleEndian(Pointer.Memory.AsSpan(Info));
			Array.Copy(Pointer.Memory, Info, Pointer.Memory, 0x9E000, length);
			var info = new MultibootV2(new Pointer(0x9E000));
			Assert.True(Select(info, out var page));
			Assert.Equal(0x9D000UL, page.ToUInt64());
		}

		[Fact]
		public void RejectsFragmentedOrReservedMemoryWithoutAFullAvailablePage()
		{
			var info = CreateInfo((0x9E000, 0x800, 1), (0x9E800, 0x800, 1), (0x30000, 0x6E000, 2));
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}

		[Theory]
		[InlineData(0UL, 0UL)]
		[InlineData(ulong.MaxValue - 1, 2UL)]
		public void RejectsMalformedMapRanges(ulong start, ulong length)
		{
			var info = CreateInfo((0, 0x9FC00, 1), (start, length, 2));
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}

		[Theory]
		[InlineData(0U, 0U)]
		[InlineData(23U, 0U)]
		[InlineData(24U, 1U)]
		[InlineData(25U, 0U)]
		public void RejectsMalformedMapShape(uint entrySize, uint version)
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			Write32(MapTag + 8, entrySize);
			Write32(MapTag + 12, version);
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}

		[Fact]
		public void RejectsMissingEndTag()
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			Write32(FirstEntry + EntrySize, 7);
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}

		[Fact]
		public void RejectsReversedModuleRange()
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			var module = FirstEntry + EntrySize;
			Write32(module, 3);
			Write32(module + 4, 16);
			Write32(module + 8, 0x9F000);
			Write32(module + 12, 0x9E000);
			Write32(module + 20, 8);
			Write32(Info, (uint)(module + 24 - Info));
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}

		[Fact]
		public void SkipsModuleAndFramebufferPages()
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			var module = FirstEntry + EntrySize;
			Write32(module, 3);
			Write32(module + 4, 16);
			Write32(module + 8, 0x9E000);
			Write32(module + 12, 0x9F000);
			var framebuffer = module + 16;
			Write32(framebuffer, 8);
			Write32(framebuffer + 4, 32);
			Write64(framebuffer + 8, 0x9D000);
			Write32(framebuffer + 16, 4096);
			Write32(framebuffer + 24, 1);
			Write32(framebuffer + 36, 8);
			Write32(Info, (uint)(framebuffer + 40 - Info));
			Assert.True(Select(info, out var page));
			Assert.Equal(0x9C000UL, page.ToUInt64());
		}

		private static MultibootV2 CreateElfInfo(int entrySize, ulong address, ulong length, uint flags)
		{
			var info = CreateInfo((0, 0x9FC00, 1));
			var tag = FirstEntry + EntrySize;
			Write32(tag, 9);
			Write32(tag + 4, (uint)(20 + entrySize));
			Write32(tag + 8, 1);
			Write32(tag + 12, (uint)entrySize);
			var section = tag + 20;
			Write32(section + 8, flags);
			if (entrySize == 40)
			{
				Write32(section + 12, (uint)address);
				Write32(section + 20, (uint)length);
			}
			else
			{
				Write64(section + 16, address);
				Write64(section + 32, length);
			}
			var end = (tag + 20 + entrySize + 7) & ~7;
			Write32(end + 4, 8);
			Write32(Info, (uint)(end + 8 - Info));
			return info;
		}

		[Theory]
		[InlineData(40, 0x9E000UL, 0x1000UL, 2u, 0x9D000u)]
		[InlineData(64, 0x9DFFFUL, 2UL, 2u, 0x9C000u)]
		[InlineData(40, 0x9E000UL, 0x1000UL, 0u, 0x9E000u)]
		[InlineData(64, 0x9E000UL, 0UL, 2u, 0x9E000u)]
		[InlineData(64, 0x9F000UL, 1UL, 2u, 0x9E000u)]
		public void ExcludesAllocatedElfSections(int entrySize, ulong address, ulong length, uint flags, uint expected)
		{
			var info = CreateElfInfo(entrySize, address, length, flags);
			Assert.True(Select(info, out var page));
			Assert.Equal(expected, page.ToUInt32());
		}

		[Theory]
		[InlineData(0, 0u)]
		[InlineData(1, 41u)]
		[InlineData(2, 2u)]
		[InlineData(3, 1u)]
		[InlineData(4, 19u)]
		public void RejectsMalformedElfSectionTags(int field, uint value)
		{
			var info = CreateElfInfo(40, 0x100000, 4096, 2);
			var tag = FirstEntry + EntrySize;
			var offset = field == 0 ? 8 : field == 1 ? 12 : field == 2 ? 8 : field == 3 ? 16 : 4;
			Write32(tag + offset, value);
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}

		[Theory]
		[InlineData(64, ulong.MaxValue - 1, 2UL)]
		[InlineData(40, 0xFFFFFFFFUL, 2UL)]
		public void RejectsOverflowingElfSectionRange(int entrySize, ulong address, ulong length)
		{
			var info = CreateElfInfo(entrySize, address, length, 2);
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}

		[Fact]
		public void RejectsDuplicateElfSectionTags()
		{
			var info = CreateElfInfo(40, 0x100000, 4096, 2);
			var first = FirstEntry + EntrySize;
			var second = (first + 60 + 7) & ~7;
			Array.Copy(Pointer.Memory, first, Pointer.Memory, second, 60);
			var end = (second + 60 + 7) & ~7;
			Write32(end + 4, 8);
			Write32(Info, (uint)(end + 8 - Info));
			Assert.False(Select(info, out var page));
			Assert.True(page.IsNull);
		}
	}
}
