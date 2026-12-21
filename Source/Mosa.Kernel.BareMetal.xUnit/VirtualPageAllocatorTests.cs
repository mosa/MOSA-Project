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
		internal static uint UsedPages => 0;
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
			var worker = Task.Run(() =>
			{
				Platform.Interrupt.State = 0x200;
				var page = VirtualPageAllocator.ReservePage();
				return (page.ToUInt64(), Platform.Interrupt.State);
			});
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
