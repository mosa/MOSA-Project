// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal
{
	internal static class Page
	{
		internal const uint Size = 4096;
		internal static void ClearPage(Pointer page) => throw new NotSupportedException();
	}

	internal static class PageFrameAllocator
	{
		internal static uint TotalPages;
		internal static uint UsedPages => 0;
		internal static uint FreePages => 0;
		internal static uint ReservedStart;
		internal static uint ReservedCount;
		internal static int ReservationCalls;
		internal static Pointer Allocate(uint count = 1) => throw new NotSupportedException();
		internal static uint ConvertToPageNumber(Pointer page) => throw new NotSupportedException();
		internal static void ReservePages(uint start, uint count)
		{
			ReservedStart = start;
			ReservedCount = count;
			ReservationCalls++;
		}
	}

	internal static class PageTable
	{
		internal static int MappingCalls;
		internal static ulong LastVirtualAddress;
		internal static ulong LastPhysicalAddress;
		internal static void MapVirtualAddressToPhysical(Pointer virtualPage, Pointer physicalPage, bool present)
		{
			LastVirtualAddress = virtualPage.ToUInt64();
			LastPhysicalAddress = physicalPage.ToUInt64();
			MappingCalls++;
		}
		internal static Pointer GetPhysicalAddressFromVirtual(Pointer virtualPage) => throw new NotSupportedException();
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class VirtualPageAllocatorTests
	{
		private static void ResetPhysicalMapping(uint totalPages)
		{
			PageFrameAllocator.TotalPages = totalPages;
			PageFrameAllocator.ReservedStart = 0;
			PageFrameAllocator.ReservedCount = 0;
			PageFrameAllocator.ReservationCalls = 0;
			PageTable.MappingCalls = 0;
			PageTable.LastVirtualAddress = 0;
			PageTable.LastPhysicalAddress = 0;
		}

		[Fact]
		public void MapPhysicalAllowsFramebufferOutsideTrackedMemory()
		{
			ResetPhysicalMapping(256 * 1024 * 1024 / Page.Size);
			const ulong address = 0xFD000000UL;

			var result = VirtualPageAllocator.MapPhysical(new Pointer(address), 3 * Page.Size);

			Assert.Equal(address, result.ToUInt64());
			Assert.Equal(0, PageFrameAllocator.ReservationCalls);
			Assert.Equal(3, PageTable.MappingCalls);
			Assert.Equal(address + 2 * Page.Size, PageTable.LastVirtualAddress);
			Assert.Equal(address + 2 * Page.Size, PageTable.LastPhysicalAddress);
		}

		[Fact]
		public void MapPhysicalReservesOnlyTrackedPagesAtMemoryBoundary()
		{
			ResetPhysicalMapping(16);
			var address = new Pointer(14 * Page.Size);

			var result = VirtualPageAllocator.MapPhysical(address, 4 * Page.Size);

			Assert.Equal(address, result);
			Assert.Equal(1, PageFrameAllocator.ReservationCalls);
			Assert.Equal(14u, PageFrameAllocator.ReservedStart);
			Assert.Equal(2u, PageFrameAllocator.ReservedCount);
			Assert.Equal(4, PageTable.MappingCalls);
			Assert.Equal(17 * Page.Size, PageTable.LastPhysicalAddress);
		}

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

		[Fact]
		public async Task ContendedReservationServicesShootdownsWithoutEnablingInterrupts()
		{
			VirtualPageAllocator.Setup();
			var field = typeof(VirtualPageAllocator).GetField("allocatorLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
			Assert.NotNull(field);
			using var serviced = new ManualResetEventSlim();
			var stateDuringService = uint.MaxValue;
			Platform.Interrupt.ShootdownService = () =>
			{
				stateDuringService = Platform.Interrupt.State;
				serviced.Set();
			};
			field.SetValue(null, 1);
			var worker = Task.Factory.StartNew(() =>
			{
				Platform.Interrupt.State = 0x200;
				var page = VirtualPageAllocator.ReservePage();
				return (page.ToUInt64(), Platform.Interrupt.State);
			}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			try
			{
				Assert.True(serviced.Wait(TimeSpan.FromSeconds(10)));
				Assert.Equal(0u, stateDuringService);
			}
			finally
			{
				field.SetValue(null, 0);
				try
				{
					await worker.WaitAsync(TimeSpan.FromSeconds(10));
				}
				finally
				{
					Platform.Interrupt.ShootdownService = null;
				}
			}
			var result = await worker;
			Assert.Equal(0x40000000UL, result.Item1);
			Assert.Equal(0x200u, result.Item2);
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

		[Fact]
		public void UsesPlatformSelectedRangeForSubsequentReservations()
		{
			VirtualPageAllocator.Setup();
			Platform.PageTable.FindVirtualPage = (start, count, maximum) => start + 2;
			try
			{
				Assert.Equal(0x40002000UL, VirtualPageAllocator.ReservePage().ToUInt64());
				Platform.PageTable.FindVirtualPage = null;
				Assert.Equal(0x40003000UL, VirtualPageAllocator.ReservePage().ToUInt64());
			}
			finally
			{
				Platform.PageTable.FindVirtualPage = null;
			}
		}

		[Theory]
		[InlineData(false, 0u)]
		[InlineData(true, 0x200u)]
		public void RejectsInvalidPlatformRangeWithoutConsumingReservation(bool belowStart, uint state)
		{
			VirtualPageAllocator.Setup();
			Platform.Interrupt.State = state;
			Platform.PageTable.FindVirtualPage = (start, count, maximum) => belowStart ? start - 1 : maximum;
			try
			{
				Assert.Throws<InvalidOperationException>(() => VirtualPageAllocator.ReservePage());
				Assert.Equal(state, Platform.Interrupt.State);
				Platform.PageTable.FindVirtualPage = null;
				Assert.Equal(0x40000000UL, VirtualPageAllocator.ReservePage().ToUInt64());
				Assert.Equal(state, Platform.Interrupt.State);
			}
			finally
			{
				Platform.PageTable.FindVirtualPage = null;
			}
		}

		[Theory]
		[InlineData(0u)]
		[InlineData(0x200u)]
		public void UnsupportedReleaseFailsWithoutReusingReservation(uint state)
		{
			VirtualPageAllocator.Setup();
			Platform.Interrupt.State = state;
			var page = VirtualPageAllocator.ReservePage();

			Assert.Throws<InvalidOperationException>(() => VirtualPageAllocator.Release(page, 1));
			Assert.Equal(state, Platform.Interrupt.State);
			Assert.Equal(0x40001000UL, VirtualPageAllocator.ReservePage().ToUInt64());
		}
	}
}
