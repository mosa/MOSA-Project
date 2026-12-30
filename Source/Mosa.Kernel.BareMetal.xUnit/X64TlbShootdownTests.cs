// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using System.Threading.Tasks;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Runtime.x64
{
	internal static class Native
	{
		[ThreadStatic] internal static int ProcessorId;
		[ThreadStatic] internal static ulong Cr4;
		internal static readonly int[] Flushes = new int[256];
		internal static readonly long[] Invalidated = new long[256];
		internal static ulong CpuIdRAX(uint eax, ulong ecx) => 0;
		internal static ulong CpuIdRBX(uint eax, uint ecx) => (ulong)ProcessorId << 24;
		internal static ulong CpuIdRBX(uint eax, ulong ecx) => (ulong)ProcessorId << 24;
		internal static ulong CpuIdRCX(uint eax, ulong ecx) => 0;
		internal static ulong CpuIdRDX(uint eax, ulong ecx) => 0;
		internal static ulong GetCR3() => 0x1000;
		internal static void SetCR3(ulong value) => Interlocked.Increment(ref Flushes[ProcessorId]);
		internal static ulong GetCR4() => Cr4;
		internal static void SetCR4(ulong value)
		{
			Cr4 = value;
			Interlocked.Increment(ref Flushes[ProcessorId]);
		}
		internal static void Invlpg(ulong value) => Interlocked.Exchange(ref Invalidated[ProcessorId], unchecked((long)value));
		internal static void Pause() => Thread.Yield();
	}
}

namespace Mosa.Kernel.BareMetal.x64
{
	internal static class ApStartup
	{
		internal static int GetProcessorIndex() => Mosa.Runtime.x64.Native.ProcessorId == 12 ? 0 : Mosa.Runtime.x64.Native.ProcessorId == 44 ? 1 : 2;
	}

	internal static class PageTable
	{
		private static int gate;
		internal static bool Valid;
		internal static uint LockMappings()
		{
			while (Interlocked.CompareExchange(ref gate, 1, 0) != 0)
			{
				TlbShootdown.ServicePending();
				System.Threading.Thread.Yield();
			}
			return 0;
		}
		internal static void UnlockMappings(uint state) => Interlocked.Exchange(ref gate, 0);
		internal static bool IsSmpApicMappingValid(ulong physical, ulong pat, byte memoryType, Pointer mapping) => Valid;
	}

	internal static class LocalAPIC
	{
		internal static bool FailSend;
		internal static int Sent;
		internal static bool TrySendShootdown(Pointer mapping, byte destination)
		{
			Interlocked.Increment(ref Sent);
			return !FailSend;
		}
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	using Mosa.Kernel.BareMetal.x64;
	using Native = Mosa.Runtime.x64.Native;

	[CollectionDefinition(Name, DisableParallelization = true)]
	public class X64TlbShootdownCollection
	{
		public const string Name = "x64 TLB shootdown";
	}

	[Collection(X64TlbShootdownCollection.Name)]
	public class X64TlbShootdownTests
	{
		[Fact]
		public async Task RegistersProcessorsAndAcknowledgesEveryMappingGeneration()
		{
			Pointer.Memory = new byte[0x12000];
			new Pointer(0x10000).Store32(0x20, 12u << 24);
			PageTable.Valid = false;
			LocalAPIC.Sent = 0;
			Native.ProcessorId = 12;
			var mapping = new Pointer(0x10000);
			Assert.Throws<InvalidOperationException>(() => TlbShootdown.Initialize(new[] { 12, 12 }, mapping, 0, 0, 0));
			Assert.Throws<InvalidOperationException>(() => TlbShootdown.Initialize(new[] { 12, 44 }, mapping, 0, 0, 0));
			PageTable.Valid = true;
			TlbShootdown.Initialize(new[] { 12, 44, 45 }, mapping, 0, 0, 0);
			Native.ProcessorId = 44;
			var notStartedState = PageTable.LockMappings();
			try { Assert.Throws<InvalidOperationException>(() => TlbShootdown.Invalidate(0x1000)); }
			finally { PageTable.UnlockMappings(notStartedState); }
			Assert.Equal(0, LocalAPIC.Sent);
			Native.ProcessorId = 12;
			TlbShootdown.RevokeProcessor(2);
			Native.ProcessorId = 45;
			Assert.False(TlbShootdown.RegisterProcessor());
			Assert.False(TlbShootdown.RegisterProcessor());
			Assert.Equal(0, Volatile.Read(ref Native.Flushes[45]));
			var rejectedState = PageTable.LockMappings();
			try { Assert.Throws<InvalidOperationException>(() => TlbShootdown.Invalidate(0x2000)); }
			finally { PageTable.UnlockMappings(rejectedState); }
			Assert.Equal(0, LocalAPIC.Sent);
			Native.ProcessorId = 12;
			var state = PageTable.LockMappings();
			try { TlbShootdown.Invalidate(0x1000, TlbShootdownOperation.Unmap); }
			finally { PageTable.UnlockMappings(state); }
			Assert.Equal(1u, TlbShootdown.Counters.GetRequests(0, TlbShootdownOperation.Unmap));
			Assert.Equal(1u, TlbShootdown.Counters.GetAcknowledgements(0, TlbShootdownOperation.Unmap));
			Assert.Equal(0u, TlbShootdown.Counters.GetRequests(1, TlbShootdownOperation.Unmap));
			Assert.Equal(0u, TlbShootdown.Counters.GetRequests(2, TlbShootdownOperation.Unmap));
			Assert.Equal(0, LocalAPIC.Sent);
			using var ready = new ManualResetEventSlim();
			using var stop = new ManualResetEventSlim();
			var worker = Task.Factory.StartNew(() =>
			{
				Native.ProcessorId = 44;
				Native.Cr4 = 1UL << 7;
				Assert.True(TlbShootdown.RegisterProcessor());
				ready.Set();
				while (!stop.IsSet)
					TlbShootdown.ServicePending();
			}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			try
			{
				Assert.True(ready.Wait(TimeSpan.FromSeconds(10)));
				Assert.Equal(2, Volatile.Read(ref Native.Flushes[44]));
				for (var round = 1; round <= 4; round++)
				{
					var address = (ulong)(round * 0x1000);
					var operation = round % 2 == 0 ? TlbShootdownOperation.Unmap : TlbShootdownOperation.Protect;
					var requests = TlbShootdown.Counters.GetRequests(1, operation);
					var acknowledgements = TlbShootdown.Counters.GetAcknowledgements(1, operation);
					state = PageTable.LockMappings();
					try { TlbShootdown.Invalidate(address, operation); }
					finally { PageTable.UnlockMappings(state); }
					Assert.Equal(requests + 1, TlbShootdown.Counters.GetRequests(1, operation));
					Assert.Equal(acknowledgements + 1, TlbShootdown.Counters.GetAcknowledgements(1, operation));
					Assert.Equal(0u, TlbShootdown.Counters.GetRequests(2, operation));
					Assert.Equal(0u, TlbShootdown.Counters.GetAcknowledgements(2, operation));
					Assert.Equal((long)address, Interlocked.Read(ref Native.Invalidated[44]));
				}
				Assert.Equal(4, Volatile.Read(ref LocalAPIC.Sent));
				var requestsBeforeFailure = TlbShootdown.Counters.GetRequests(1, TlbShootdownOperation.Unmap);
				var acknowledgementsBeforeFailure = TlbShootdown.Counters.GetAcknowledgements(1, TlbShootdownOperation.Unmap);
				LocalAPIC.FailSend = true;
				state = PageTable.LockMappings();
				try { Assert.Throws<InvalidOperationException>(() => TlbShootdown.Invalidate(0x9000, TlbShootdownOperation.Unmap)); }
				finally { PageTable.UnlockMappings(state); }
				LocalAPIC.FailSend = false;
				Assert.Equal(requestsBeforeFailure, TlbShootdown.Counters.GetRequests(1, TlbShootdownOperation.Unmap));
				Assert.Equal(acknowledgementsBeforeFailure, TlbShootdown.Counters.GetAcknowledgements(1, TlbShootdownOperation.Unmap));

				using var revokeStarted = new ManualResetEventSlim();
				Task revoker = null;
				state = PageTable.LockMappings();
				try
				{
					revoker = Task.Factory.StartNew(() =>
					{
						Native.ProcessorId = 12;
						revokeStarted.Set();
						TlbShootdown.RevokeProcessor(1);
					}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
					Assert.True(revokeStarted.Wait(TimeSpan.FromSeconds(10)));
					Assert.False(revoker.IsCompleted);
					TlbShootdown.Invalidate(0xB000);
					Assert.Equal(0xB000, Interlocked.Read(ref Native.Invalidated[44]));
				}
				finally { PageTable.UnlockMappings(state); }
				await revoker;
			}
			finally
			{
				stop.Set();
				await worker;
			}
			Native.ProcessorId = 12;
			LocalAPIC.FailSend = true;
			var sends = Volatile.Read(ref LocalAPIC.Sent);
			state = PageTable.LockMappings();
			try { TlbShootdown.Invalidate(0xA000); }
			finally { PageTable.UnlockMappings(state); }
			Assert.Equal(sends, Volatile.Read(ref LocalAPIC.Sent));
			Native.ProcessorId = 44;
			Assert.False(TlbShootdown.RegisterProcessor());
			Assert.Equal(2, Volatile.Read(ref Native.Flushes[44]));
		}
	}
}
