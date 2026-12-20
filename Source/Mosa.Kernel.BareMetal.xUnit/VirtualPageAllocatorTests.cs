// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceSystem.Misc
{
	internal enum PlatformArchitecture { X86, ARM32 }
}

namespace Mosa.Kernel.BareMetal
{
	internal static class Page
	{
		internal const uint Size = 4096;
		internal static void ClearPage(Pointer page) => throw new NotSupportedException();
	}

	internal static class PageFrameAllocator
	{
		internal static uint TotalPages => 0;
		internal static Pointer Allocate(uint count = 1) => throw new NotSupportedException();
		internal static uint ConvertToPageNumber(Pointer page) => throw new NotSupportedException();
		internal static void ReservePages(uint start, uint count) => throw new NotSupportedException();
	}

	internal static class PageTable
	{
		internal static void MapVirtualAddressToPhysical(Pointer virtualPage, Pointer physicalPage, bool present) => throw new NotSupportedException();
		internal static Pointer GetPhysicalAddressFromVirtual(Pointer virtualPage) => throw new NotSupportedException();
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class VirtualPageAllocatorTests
	{
		[Fact]
		public void ConcurrentReservationsAreDisjointAndContiguous()
		{
			VirtualPageAllocator.Setup();
			var ranges = new (ulong Start, uint Count)[2048];
			Parallel.For(0, ranges.Length, index =>
			{
				var count = (uint)(index % 4 + 1);
				ranges[index] = (VirtualPageAllocator.ReservePages(count).ToUInt64(), count);
			});

			Array.Sort(ranges, (left, right) => left.Start.CompareTo(right.Start));
			var next = 0x40000000UL;
			foreach (var range in ranges)
			{
				Assert.Equal(next, range.Start);
				next += range.Count * Page.Size;
			}
		}

		[Theory]
		[InlineData(0u)]
		[InlineData(0x200u)]
		public void ReservationsAndFailuresRestoreInterruptState(uint state)
		{
			VirtualPageAllocator.Setup();
			Platform.Interrupt.State = state;
			Assert.Throws<InvalidOperationException>(() => VirtualPageAllocator.ReservePages(0));
			Assert.Equal(state, Platform.Interrupt.State);
			Assert.Throws<InvalidOperationException>(() => VirtualPageAllocator.ReservePages(0xB0001));
			Assert.Equal(state, Platform.Interrupt.State);
			Assert.Equal(0x40000000UL, VirtualPageAllocator.ReservePage().ToUInt64());
			Assert.Equal(state, Platform.Interrupt.State);
			Assert.Equal(0x40001000UL, VirtualPageAllocator.ReservePages(0xAFFFF).ToUInt64());
			Assert.Throws<InvalidOperationException>(() => VirtualPageAllocator.ReservePage());
			Assert.Equal(state, Platform.Interrupt.State);
		}
	}
}
