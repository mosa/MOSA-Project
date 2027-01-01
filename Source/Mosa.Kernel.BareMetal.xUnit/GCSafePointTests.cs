// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.GC;
using Mosa.Runtime;
using Xunit;
using KernelThread = Mosa.Kernel.BareMetal.Thread;

namespace Mosa.Runtime
{
	[AttributeUsage(AttributeTargets.Class)]
	internal sealed class NoManagedAllocationAttribute : Attribute;
}

namespace Mosa.Kernel.BareMetal
{
	internal static class Scheduler
	{
		internal static KernelThread Current;
		internal static bool HasCurrentThread => Current != null;
		internal static int StartedProcessorCount => Platform.Scheduler.SlotCount;
		internal static uint ThreadSlotCount => 4096;
		internal static int ProcessorSlotCount => 0;
		internal static void ParallelFor(int startIndex, int endIndex, Action<int> action)
		{
			for (var index = startIndex; index < endIndex; index++)
				action(index);
		}
		internal static int CaptureActiveThreads(ThreadSnapshot[] buffer, int startIndex = 0) => 0;
		internal static uint GetProcessorClockTicks(int processor) => 0;
		internal static uint GetProcessorIdleClockTicks(int processor) => 0;
		internal static KernelThread GetCurrentThread() => Current;
		internal static KernelThread GetFailureThread() => Current;
		internal static uint CreateThread(System.Threading.ThreadStart start, string name) => 1;
		internal static uint CreateThread(System.Threading.ThreadStart start, string name, SchedulerPriority priority) => 1;
		internal static uint CreateThreadOnProcessor(System.Threading.ThreadStart start, int processor, string name, SchedulerPriority priority) => 1;
		internal static readonly List<(KernelThread Thread, System.Threading.ThreadStart Start)> RecyclableThreads = new();
		internal static KernelThread CreateRecyclableThread(System.Threading.ThreadStart start, string name, SchedulerPriority priority)
		{
			var thread = new KernelThread((uint)(RecyclableThreads.Count + 1)) { Name = name, ID = (uint)(RecyclableThreads.Count + 1), Status = System.Threading.ThreadStatus.Running };
			RecyclableThreads.Add((thread, start));
			return thread;
		}
		internal static bool TryRecycleThread(KernelThread thread) => thread.Status == System.Threading.ThreadStatus.Terminated;
		internal static bool TryGetThread(uint slot, out KernelThread thread) { thread = null; return false; }
		internal static void IdleForStatistics() { }
		internal static bool TryCancelSystemCall(SystemCallRequest request) => false;
	}

	internal static class Platform
	{
		[ThreadStatic] internal static uint PerformanceCounterFrequency;
		[ThreadStatic] internal static byte TimeSecond;
		internal static Time GetTime() => new(TimeSecond, 0, 0, 1, 1, 2026);
		internal static bool TryGetTime(out Time time) { time = GetTime(); return true; }
		internal static uint GetPerformanceCounterFrequency() => PerformanceCounterFrequency;
		internal static uint GetPerformanceCounterMask() => uint.MaxValue;
		internal static uint ReadPerformanceCounter() => PerformanceCounterFrequency != 0 ? 0u : throw new InvalidOperationException("Performance counter unavailable.");
		internal static bool InitializeFallbackPerformanceTimer() => false;
		internal static bool IsQemuMicrovmLegacyTimerProfile() => false;
		internal static bool TryGetUptime(out ulong tenths) { tenths = 0; return false; }
		internal static Action<byte> ConsoleOutput;
		internal static void ConsoleWrite(byte value) => ConsoleOutput?.Invoke(value);
		internal static Mosa.DeviceSystem.Misc.PlatformArchitecture GetPlatformArchitecture() => Mosa.DeviceSystem.Misc.PlatformArchitecture.X86;
		internal static Pointer GetVirtualAddressFromPhysical(Pointer address) => address;

		internal static class IO
		{
			[ThreadStatic] internal static Action<ushort, byte> Write;
			[ThreadStatic] internal static Func<ushort, byte> Read;
			internal static void Out8(ushort address, byte value) => Write(address, value);
			internal static byte In8(ushort address) => Read(address);
		}

		internal static class Scheduler
		{
			internal static int SlotCount;
			internal static int GetProcessorSlotCount() => SlotCount;
			internal static int GetProcessorIndex() => 0;
			internal static void Yield() { }
		}

		internal static class PageTable
		{
			internal static bool Succeeds;
			internal static int Changes;
			internal static Func<ulong, uint, ulong, ulong> FindVirtualPage;
			internal static ulong FindAvailableVirtualPage(ulong startPage, uint count, ulong maximumPage) =>
				FindVirtualPage == null ? startPage : FindVirtualPage(startPage, count, maximumPage);
			internal static bool SetGCPollPagePresent(bool present)
			{
				Changes++;
				return Succeeds;
			}
		}

		internal static class Interrupt
		{
			internal static int Broadcasts;
			[ThreadStatic] internal static uint State;
			internal static Action ShootdownService;
			internal static void BroadcastFixedVector(uint vector) => Broadcasts++;
			internal static void Enable() { }
			internal static void ServicePendingShootdown() => ShootdownService?.Invoke();
			internal static uint SaveAndDisable()
			{
				var state = State;
				State = 0;
				return state;
			}
			internal static void Restore(uint state) => State = state;
		}
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class GCSafePointTests
	{
		private static void SetUp(int slots, bool mapped = true)
		{
			Scheduler.Current = new KernelThread(1);
			Platform.Scheduler.SlotCount = slots;
			Platform.PageTable.Succeeds = mapped;
			Platform.PageTable.Changes = 0;
			Platform.Interrupt.Broadcasts = 0;
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(8)]
		public void EnvironmentProcessorCountMatchesStartedSchedulerProcessors(int slots)
		{
			SetUp(slots);
			Assert.Equal(Scheduler.StartedProcessorCount, Korlib.EnvironmentPlug.GetProcessorCount());
		}

		[Theory]
		[InlineData(0)]
		[InlineData(2)]
		[InlineData(8)]
		public void RejectsUnsupportedSlotCountsBeforeChangingPollPage(int slots)
		{
			SetUp(slots);
			Assert.False(GCSafePoint.RequestStop());
			Assert.False(GCSafePoint.IsStopRequested);
			Assert.Equal(0, Platform.PageTable.Changes);
			Assert.Equal(0, Platform.Interrupt.Broadcasts);
		}

		[Fact]
		public void SingleSlotCanStopAndRelease()
		{
			SetUp(1);
			Assert.True(GCSafePoint.RequestStop());
			try
			{
				Assert.True(GCSafePoint.IsStopRequested);
				Assert.True(GCSafePoint.IsCoordinator(Scheduler.Current));
				Assert.False(GCSafePoint.RequestStop());
				Assert.Equal(1, Platform.PageTable.Changes);
			}
			finally
			{
				Assert.True(GCSafePoint.Release());
			}
			Assert.False(GCSafePoint.IsStopRequested);
			Assert.Equal(2, Platform.PageTable.Changes);
		}

		[Fact]
		public void FailedUnmapRestoresIdleState()
		{
			SetUp(1, false);
			Assert.False(GCSafePoint.RequestStop());
			Assert.False(GCSafePoint.IsStopRequested);
			Assert.Equal(1, Platform.PageTable.Changes);
			Assert.Equal(0, Platform.Interrupt.Broadcasts);
		}
	}
}
