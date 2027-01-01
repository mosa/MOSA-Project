// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x86;
using Mosa.Runtime;
using Mosa.Runtime.x86;
using Xunit;

namespace Mosa.Runtime.x86
{
	internal static class InterruptState
	{
		internal static uint SaveAndDisable() => Mosa.Kernel.BareMetal.Platform.Interrupt.SaveAndDisable();
		internal static void Restore(uint state) => Mosa.Kernel.BareMetal.Platform.Interrupt.Restore(state);
	}

	internal static class Native
	{
		internal static bool HasApic = true;
		[ThreadStatic] internal static int Processor;
		internal static readonly int[] Flushes = new int[3];
		internal static uint GetCR3() => 0x1000;
		internal static void SetCR3(uint value) => System.Threading.Interlocked.Increment(ref Flushes[Processor]);
		internal static uint CpuIdEAX(uint eax, uint ecx) => 0;
		internal static uint CpuIdEBX(uint eax, uint ecx) => 0;
		internal static uint CpuIdEDX(uint eax, uint ecx) => HasApic ? 1u << 9 : 0;
		internal static int Counter;
		internal static int CounterStep;
		internal static uint In32(ushort port) => unchecked((uint)System.Threading.Interlocked.Add(ref Counter, CounterStep));
		internal static void Pause() { }
	}

	internal static class MSR
	{
		internal static bool Available = true;
		internal static ulong Base;
		internal static bool HasMSR() => Available;
		internal static ulong GetMSR(uint address) => Base;
		internal static void SetMSR(uint address, uint low, uint high) => Base = low | ((ulong)high << 32);
	}
}

namespace Mosa.Kernel.BareMetal.x86
{
	internal static class ApStartup
	{
		internal const uint HandoffSize = 64;
		internal const uint StackSize = 16384;
	}

	internal static class PageTable
	{
		internal static bool Valid;
		internal static bool CandidateMappingValid;
		internal static Pointer Mapping;
		internal static bool TryGetVerifiedLocalApicMapping(out Pointer mapping)
		{
			mapping = Valid ? Mapping : Pointer.Zero;
			return Valid;
		}
		internal static bool IsTrampolineCandidateMappingVerified(Pointer candidate) => CandidateMappingValid;
	}

	internal static class ProcessorTopology
	{
		internal static bool TrampolinePageOwnershipVerified;
		internal static bool TrampolinePageMappingVerified;
		internal static Pointer TrampolinePage;
		internal static Pointer FirstCandidate;
		internal static Pointer SecondCandidate;
		internal static uint BootstrapApicId;
		internal static uint FirstApicId;
		internal static int Count => 5;
		internal static bool IsEnabled(int index) => index != 2;
		internal static bool IsX2Apic(int index) => index == 3;
		internal static uint GetApicId(int index) => index == 1 ? FirstApicId : (uint)index;
		internal static int GetSchedulerSlot(int index) => index == 1 ? 1 : 0;
		internal static Pointer GetTrampolineCandidate(int index) => index == 1 ? FirstCandidate : index == 4 ? SecondCandidate : Pointer.Zero;
	}

	internal static class PlatformPlug
	{
		internal static class SchedulerPlug
		{
			internal static int GetProcessorIndex() => Native.Processor;
		}
	}
}

namespace Mosa.Kernel.BareMetal
{
	internal readonly struct Hex
	{
		internal Hex(uint value) { }
	}

	internal static class Debug
	{
		[ThreadStatic]
		internal static bool IsEnabled;
		[ThreadStatic]
		internal static Action<string, string> ObserveFirmwareReport;

		internal static void WriteLine(string message) { }
		internal static void WriteFailureContext(string message) { }
		internal static void WriteLine(string message, Hex value) { }
		internal static void WriteLineM1(string severity, string component, string eventName) => ObserveFirmwareReport?.Invoke(eventName, null);
		internal static void WriteLineM1(string severity, string component, string eventName, string key, string value) => ObserveFirmwareReport?.Invoke(eventName, value);
		internal static void WriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) { }
		internal static void WriteLineM1(string severity, string component, string eventName, string key1, ulong value1, string key2, ulong value2) { }
		internal static void WriteLineM1(string severity, string component, string eventName, string key, ulong value) { }
		internal static void Fatal() => throw new InvalidOperationException("Fatal kernel error");
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	using PageTable = Mosa.Kernel.BareMetal.x86.PageTable;

	public class LocalApicAttachmentTests
	{
		private const uint ApicBase = 0x10000;
		private const uint InitAssert = LocalAPIC.IPI_DELIVERY_MODE_INIT | LocalAPIC.IPI_LEVEL_ASSERT | LocalAPIC.IPI_TRIGGER_LEVEL;
		private static Pointer Apic => new(ApicBase);

		private static void SetUp()
		{
			Pointer.Memory = new byte[0x12000];
			Pointer.SimulatePendingIpiOnWrite = false;
			PageTable.Mapping = Apic;
			PageTable.Valid = true;
			PageTable.CandidateMappingValid = true;
			Native.HasApic = true;
			Native.Counter = 0;
			Native.CounterStep = 5000;
			FirmwarePerformanceTimer.Configure(0x408, false);
			MSR.Available = true;
			MSR.Base = ApicBase | LocalAPIC.IA32_APIC_BASE_MSR_ENABLE | (1u << 8);
			ProcessorTopology.BootstrapApicId = 0;
			ProcessorTopology.FirstApicId = 1;
			ProcessorTopology.TrampolinePage = new Pointer(0x9000);
			ProcessorTopology.FirstCandidate = new Pointer(0x9000);
			ProcessorTopology.SecondCandidate = new Pointer(0x8000);
			ProcessorTopology.TrampolinePageMappingVerified = true;
			ProcessorTopology.TrampolinePageOwnershipVerified = true;
			Apic.Store32(0xF0, 0x1FF);
			Apic.Store32(LocalAPIC.LVT_LINT0, LocalAPIC.LVT_MASK);
			Apic.Store32(LocalAPIC.LVT_LINT1, LocalAPIC.LVT_MASK);
			LocalAPIC.Setup(Apic);
			Assert.True(LocalAPIC.IsInitialized);
		}

		[Theory]
		[InlineData(0u)]
		[InlineData(0x200u)]
		public void TimerCalibrationRestoresBootstrapRegistersAndInterrupts(uint state)
		{
			SetUp();
			Apic.Store32(0x320, LocalAPIC.LVT_MASK | 0x40);
			Apic.Store32(0x3E0, 11);
			Apic.Store32(0x380, 123);
			Apic.Store32(0x390, uint.MaxValue - 256);
			Mosa.Kernel.BareMetal.Platform.Interrupt.State = state;
			LocalAPIC.CalibrateSchedulerTimer();
			Assert.Equal(LocalAPIC.LVT_MASK | 0x40, Apic.Load32(0x320));
			Assert.Equal(11u, Apic.Load32(0x3E0));
			Assert.Equal(123u, Apic.Load32(0x380));
			Assert.Equal(state, Mosa.Kernel.BareMetal.Platform.Interrupt.State);
		}

		[Fact]
		public void FailedCalibrationRestoresRegistersAndCannotStartTimer()
		{
			SetUp();
			Apic.Store32(0x320, LocalAPIC.LVT_MASK | 0x40);
			Apic.Store32(0x3E0, 11);
			Apic.Store32(0x380, 123);
			FirmwarePerformanceTimer.Configure(0, false);
			Mosa.Kernel.BareMetal.Platform.Interrupt.State = 0x200;
			Assert.Throws<InvalidOperationException>(LocalAPIC.CalibrateSchedulerTimer);
			Assert.Equal(LocalAPIC.LVT_MASK | 0x40, Apic.Load32(0x320));
			Assert.Equal(11u, Apic.Load32(0x3E0));
			Assert.Equal(123u, Apic.Load32(0x380));
			Assert.Equal(0x200u, Mosa.Kernel.BareMetal.Platform.Interrupt.State);
			MSR.Base &= ~(1ul << 8);
			Assert.Throws<InvalidOperationException>(LocalAPIC.StartSchedulerTimer);
		}

		[Theory]
		[InlineData(0xFFu)]
		[InlineData(0x1FFu)]
		public void ApTimerEnablesSoftwareApicAndUsesCalibratedCount(uint spurious)
		{
			SetUp();
			Apic.Store32(0x320, LocalAPIC.LVT_MASK);
			Apic.Store32(0x390, uint.MaxValue - 256);
			LocalAPIC.CalibrateSchedulerTimer();
			MSR.Base &= ~(1ul << 8);
			Apic.Store32(0xF0, spurious);
			LocalAPIC.StartSchedulerTimer();
			Assert.Equal(0x1FFu, Apic.Load32(0xF0));
			Assert.Equal(3u, Apic.Load32(0x3E0));
			Assert.Equal((1u << 17) | InterruptVector.SchedulerTimer, Apic.Load32(0x320));
			Assert.Equal(256u, Apic.Load32(0x380));
		}

		[Fact]
		public void FirmwareOwnedTimerIsNotOverwritten()
		{
			SetUp();
			Apic.Store32(0x320, 0x40);
			Apic.Store32(0x380, 123);
			Assert.Throws<InvalidOperationException>(LocalAPIC.CalibrateSchedulerTimer);
			Assert.Equal(0x40u, Apic.Load32(0x320));
			Assert.Equal(123u, Apic.Load32(0x380));
		}

		[Fact]
		public void ApTimerRejectsBootstrapProcessorAndAlreadyArmedTimer()
		{
			SetUp();
			Apic.Store32(0x320, LocalAPIC.LVT_MASK);
			Apic.Store32(0x390, uint.MaxValue - 256);
			LocalAPIC.CalibrateSchedulerTimer();
			Assert.Throws<InvalidOperationException>(LocalAPIC.StartSchedulerTimer);
			MSR.Base &= ~(1ul << 8);
			LocalAPIC.StartSchedulerTimer();
			Assert.Throws<InvalidOperationException>(LocalAPIC.StartSchedulerTimer);
			Assert.Equal(256u, Apic.Load32(0x380));
		}

		[Fact]
		public void ValidInitAndStartupWriteExpectedRegisters()
		{
			SetUp();
			Assert.True(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.Equal(1u << 24, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.Equal(InitAssert, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.True(LocalAPIC.TrySendIpi(1, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 9));
			Assert.Equal(LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 9u, Apic.Load32(LocalAPIC.ICR_LOW));
		}

		[Fact]
		public void PreservesExtIntAndNmiRoutingWhileSendingIpi()
		{
			SetUp();
			Apic.Store32(LocalAPIC.LVT_LINT0, 0x8700);
			Apic.Store32(LocalAPIC.LVT_LINT1, 0x8400);
			LocalAPIC.Setup(Apic);
			Assert.True(LocalAPIC.IsInitialized);
			Apic.Store32(LocalAPIC.LVT_LINT0, 0xD700);
			Assert.True(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.Equal(0xD700u, Apic.Load32(LocalAPIC.LVT_LINT0));
			Assert.Equal(0x8400u, Apic.Load32(LocalAPIC.LVT_LINT1));
		}

		[Theory]
		[InlineData(0x8600u, 0x8400u)]
		[InlineData(0x8701u, 0x8400u)]
		[InlineData(0x8700u, 0x8500u)]
		[InlineData(0x8700u, 0x8401u)]
		public void RejectsUnsupportedUnmaskedLintRoutes(uint lint0, uint lint1)
		{
			SetUp();
			Apic.Store32(LocalAPIC.LVT_LINT0, lint0);
			Apic.Store32(LocalAPIC.LVT_LINT1, lint1);
			LocalAPIC.Setup(Apic);
			Assert.False(LocalAPIC.IsInitialized);
			Assert.Equal(lint0, Apic.Load32(LocalAPIC.LVT_LINT0));
			Assert.Equal(lint1, Apic.Load32(LocalAPIC.LVT_LINT1));
		}

		[Fact]
		public void ChangedSupportedLintRouteInvalidatesAttachment()
		{
			SetUp();
			Apic.Store32(LocalAPIC.LVT_LINT0, 0x8700);
			Apic.Store32(LocalAPIC.LVT_LINT1, 0x8400);
			LocalAPIC.Setup(Apic);
			Assert.True(LocalAPIC.IsInitialized);
			Apic.Store32(LocalAPIC.LVT_LINT0, LocalAPIC.LVT_MASK);
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.False(LocalAPIC.IsInitialized);
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
		}

		[Theory]
		[InlineData(InterruptVector.GcStop)]
		[InlineData(InterruptVector.TlbShootdown)]
		public void FixedSmpVectorIsAccepted(uint vector)
		{
			SetUp();
			Assert.True(LocalAPIC.TrySendIpi(1, vector));
			Assert.Equal(1u << 24, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.Equal(vector, Apic.Load32(LocalAPIC.ICR_LOW));
		}

		[Fact]
		public void UnitTestSignalIsNotAnSmpIpi()
		{
			SetUp();
			Assert.NotEqual(InterruptVector.UnitTestSignal, InterruptVector.TlbShootdown);
			Assert.NotEqual(InterruptVector.UnitTestSignal, InterruptVector.GcStop);
			Assert.False(LocalAPIC.TrySendIpi(1, InterruptVector.UnitTestSignal));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
		}

		[Fact]
		public void ShootdownUsesLocalApicOnBothBootstrapAndSecondaryProcessors()
		{
			SetUp();
			ProcessorTopology.TrampolinePageOwnershipVerified = false;
			Assert.True(LocalAPIC.TrySendShootdown(1));
			Assert.Equal(1u << 24, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.Equal(InterruptVector.TlbShootdown, Apic.Load32(LocalAPIC.ICR_LOW));

			MSR.Base &= ~(1u << 8);
			Apic.Store32(0x20, 1u << 24);
			Assert.True(LocalAPIC.TrySendShootdown(0));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.False(LocalAPIC.TrySendShootdown(byte.MaxValue));
		}

		[Fact]
		public void ShootdownReportsIpiDeliveryFailure()
		{
			SetUp();
			Pointer.SimulatePendingIpiOnWrite = true;
			try
			{
				Assert.False(LocalAPIC.TrySendShootdown(1));
				Assert.NotEqual(0u, Apic.Load32(LocalAPIC.ICR_LOW) & LocalAPIC.ICR_DELIVERY_PENDING);
			}
			finally
			{
				Pointer.SimulatePendingIpiOnWrite = false;
			}
		}

		[Fact]
		public async System.Threading.Tasks.Task ShootdownWaitsForEachNewGenerationAndFailsWhenProcessorDoesNotRespond()
		{
			SetUp();
			var apicMemory = Pointer.Memory;
			Native.Processor = 0;
			Native.Flushes[0] = 0;
			Native.Flushes[1] = 0;
			Native.Flushes[2] = 0;
			TlbShootdown.Initialize(3);
			TlbShootdown.RevokeProcessor(2);
			Native.Processor = 2;
			var rejectedState = TlbShootdown.Enter();
			try
			{
				Assert.False(TlbShootdown.RegisterProcessor());
				Assert.False(TlbShootdown.RegisterProcessor());
			}
			finally { TlbShootdown.Exit(rejectedState); }
			Assert.Equal(0, Native.Flushes[2]);
			Native.Processor = 0;
			var initialState = TlbShootdown.Enter();
			try { TlbShootdown.Invalidate(TlbShootdownOperation.Unmap); }
			finally { TlbShootdown.Exit(initialState); }
			Assert.Equal(1u, TlbShootdown.Counters.GetRequests(0, TlbShootdownOperation.Unmap));
			Assert.Equal(1u, TlbShootdown.Counters.GetAcknowledgements(0, TlbShootdownOperation.Unmap));
			Assert.Equal(0u, TlbShootdown.Counters.GetRequests(1, TlbShootdownOperation.Unmap));
			Assert.Equal(0u, TlbShootdown.Counters.GetRequests(2, TlbShootdownOperation.Unmap));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0, Native.Flushes[1]);
			using var registered = new System.Threading.ManualResetEventSlim();
			using var stop = new System.Threading.ManualResetEventSlim();
			var worker = System.Threading.Tasks.Task.Factory.StartNew(() =>
			{
				Native.Processor = 1;
				var state = TlbShootdown.Enter();
				try { Assert.True(TlbShootdown.RegisterProcessor()); }
				finally { TlbShootdown.Exit(state); }
				registered.Set();
				while (!stop.IsSet)
					TlbShootdown.ServicePending();
			}, System.Threading.CancellationToken.None, System.Threading.Tasks.TaskCreationOptions.LongRunning, System.Threading.Tasks.TaskScheduler.Default);
			try
			{
				Assert.True(registered.Wait(TimeSpan.FromSeconds(10)));
				for (var round = 0; round < 4; round++)
				{
					var before = System.Threading.Volatile.Read(ref Native.Flushes[1]);
					var operation = round % 2 == 0 ? TlbShootdownOperation.Unmap : TlbShootdownOperation.Protect;
					var requests = TlbShootdown.Counters.GetRequests(1, operation);
					var acknowledgements = TlbShootdown.Counters.GetAcknowledgements(1, operation);
					var state = TlbShootdown.Enter();
					try { TlbShootdown.Invalidate(operation); }
					finally { TlbShootdown.Exit(state); }
					Assert.Equal(requests + 1, TlbShootdown.Counters.GetRequests(1, operation));
					Assert.Equal(acknowledgements + 1, TlbShootdown.Counters.GetAcknowledgements(1, operation));
					Assert.Equal(0u, TlbShootdown.Counters.GetRequests(2, operation));
					Assert.Equal(0u, TlbShootdown.Counters.GetAcknowledgements(2, operation));
					// An in-flight service of the previous generation may also flush.
					Assert.True(System.Threading.Volatile.Read(ref Native.Flushes[1]) > before);
				}
			}
			finally
			{
				stop.Set();
				await worker.WaitAsync(TimeSpan.FromSeconds(10));
			}

			Pointer.Memory = apicMemory;
			Native.Processor = 0;
			var requestsBeforeTimeout = TlbShootdown.Counters.GetRequests(1, TlbShootdownOperation.Unmap);
			var acknowledgementsBeforeTimeout = TlbShootdown.Counters.GetAcknowledgements(1, TlbShootdownOperation.Unmap);
			var timeoutState = TlbShootdown.Enter();
			try { Assert.Throws<InvalidOperationException>(() => TlbShootdown.Invalidate(TlbShootdownOperation.Unmap)); }
			finally { TlbShootdown.Exit(timeoutState); }
			Assert.Equal(requestsBeforeTimeout + 1, TlbShootdown.Counters.GetRequests(1, TlbShootdownOperation.Unmap));
			Assert.Equal(acknowledgementsBeforeTimeout, TlbShootdown.Counters.GetAcknowledgements(1, TlbShootdownOperation.Unmap));

			TlbShootdown.RevokeProcessor(1);
			Assert.True(TlbShootdown.IsProcessorRevoked(1));
			Native.Processor = 1;
			var registrationState = TlbShootdown.Enter();
			try { Assert.False(TlbShootdown.RegisterProcessor()); }
			finally { TlbShootdown.Exit(registrationState); }
			Native.Processor = 0;
			var revokedState = TlbShootdown.Enter();
			try { TlbShootdown.Invalidate(); }
			finally { TlbShootdown.Exit(revokedState); }
		}

		[Fact]
		public void SecondaryAttachmentDoesNotReplaceBootstrapRouting()
		{
			SetUp();
			MSR.Base &= ~(1u << 8);
			Apic.Store32(0x20, 1u << 24);
			Apic.Store32(LocalAPIC.LVT_LINT0, 0x8700);
			Assert.True(LocalAPIC.IsSecondaryProcessorAttachmentValid());

			MSR.Base |= 1u << 8;
			Apic.Store32(0x20, 0);
			Apic.Store32(LocalAPIC.LVT_LINT0, LocalAPIC.LVT_MASK);
			Assert.True(LocalAPIC.TrySendIpi(1, InitAssert));
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		[InlineData(4)]
		[InlineData(5)]
		[InlineData(6)]
		[InlineData(7)]
		[InlineData(8)]
		public void InvalidSecondaryAttachmentDoesNotInvalidateBootstrap(int change)
		{
			SetUp();
			MSR.Base &= ~(1u << 8);
			switch (change)
			{
				case 0: PageTable.Valid = false; break;
				case 1: Native.HasApic = false; break;
				case 2: MSR.Available = false; break;
				case 3: MSR.Base |= LocalAPIC.IA32_APIC_BASE_MSR_X2APIC; break;
				case 4: MSR.Base ^= 0x1000; break;
				case 5: MSR.Base |= 1u << 8; break;
				case 6: MSR.Base &= ~LocalAPIC.IA32_APIC_BASE_MSR_ENABLE; break;
				case 7: MSR.Base |= 1UL << 32; break;
				case 8: PageTable.Mapping = new Pointer(0x11000); break;
			}
			Assert.False(LocalAPIC.IsSecondaryProcessorAttachmentValid());
			Assert.True(LocalAPIC.IsInitialized);
			Assert.Equal(Apic, LocalAPIC.Pointer);
		}

		[Theory]
		[InlineData(254, true)]
		[InlineData(255, false)]
		public void PhysicalBroadcastDestinationIsNeverUsed(byte id, bool allowed)
		{
			SetUp();
			ProcessorTopology.FirstApicId = id;
			Assert.Equal(allowed, LocalAPIC.TrySendIpi(id, InitAssert));
			Assert.Equal(allowed ? (uint)id << 24 : 0u, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.Equal(allowed ? InitAssert : 0u, Apic.Load32(LocalAPIC.ICR_LOW));
		}

		[Theory]
		[InlineData(0, 0)]
		[InlineData(2, 0)]
		[InlineData(3, 0)]
		[InlineData(5, 0)]
		[InlineData(1, 1)]
		[InlineData(1, 2)]
		public void InvalidDestinationOrCommandDoesNotWriteRegisters(byte id, int commandCase)
		{
			SetUp();
			var command = commandCase == 1 ? 0u : commandCase == 2 ? LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 8u : InitAssert;
			Assert.False(LocalAPIC.TrySendIpi(id, command));
			Assert.True(LocalAPIC.IsInitialized);
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		[InlineData(3)]
		[InlineData(4)]
		[InlineData(5)]
		[InlineData(6)]
		[InlineData(7)]
		[InlineData(8)]
		[InlineData(9)]
		public void ChangedAttachmentIsInvalidatedBeforeIpi(int change)
		{
			SetUp();
			switch (change)
			{
				case 0: PageTable.Valid = false; break;
				case 1: PageTable.Mapping = new Pointer(0x11000); break;
				case 2: Native.HasApic = false; break;
				case 3: MSR.Available = false; break;
				case 4: MSR.Base |= LocalAPIC.IA32_APIC_BASE_MSR_X2APIC; break;
				case 5: MSR.Base ^= 0x1000; break;
				case 6: Apic.Store32(0x20, 1u << 24); break;
				case 7: Apic.Store32(0xF0, 0xFF); break;
				case 8: Apic.Store32(LocalAPIC.LVT_LINT0, 0); break;
				case 9: Apic.Store32(LocalAPIC.LVT_LINT1, 0); break;
			}
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.False(LocalAPIC.IsInitialized);
			Assert.True(LocalAPIC.Pointer.IsNull);
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Fact]
		public void UnverifiedOwnershipBlocksIpiWithoutInvalidatingAttachment()
		{
			SetUp();
			ProcessorTopology.TrampolinePageOwnershipVerified = false;
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.True(LocalAPIC.IsInitialized);
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Fact]
		public void StartupIpiRequiresVerifiedTrampolineMapping()
		{
			SetUp();
			ProcessorTopology.TrampolinePageMappingVerified = false;
			Assert.False(LocalAPIC.TrySendIpi(1, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 9));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Fact]
		public void StartupVectorMustBelongToDestination()
		{
			SetUp();
			Assert.False(LocalAPIC.TrySendIpi(4, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 9));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.True(LocalAPIC.TrySendIpi(4, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 8));
			Assert.Equal(4u << 24, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.Equal(LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 8u, Apic.Load32(LocalAPIC.ICR_LOW));
		}

		[Theory]
		[InlineData(0u)]
		[InlineData(0x9001u)]
		[InlineData(0x100000u)]
		public void MissingOrInvalidCandidateBlocksInit(uint candidate)
		{
			SetUp();
			ProcessorTopology.FirstCandidate = new Pointer(candidate);
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Fact]
		public void ChangedCandidateMappingBlocksInitAndStartup()
		{
			SetUp();
			PageTable.CandidateMappingValid = false;
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.False(LocalAPIC.TrySendIpi(1, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | 9));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Fact]
		public void PendingDeliveryTimesOutWithoutNewCommand()
		{
			SetUp();
			Apic.Store32(LocalAPIC.ICR_LOW, LocalAPIC.ICR_DELIVERY_PENDING);
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.Equal(LocalAPIC.ICR_DELIVERY_PENDING, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Fact]
		public void DeliveryTimeoutAfterWriteReportsFailure()
		{
			SetUp();
			Pointer.SimulatePendingIpiOnWrite = true;
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.Equal(1u << 24, Apic.Load32(LocalAPIC.ICR_HIGH));
			Assert.Equal(InitAssert | LocalAPIC.ICR_DELIVERY_PENDING, Apic.Load32(LocalAPIC.ICR_LOW));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void StartupTimerUsesCounterAndHandlesRollover(bool is32Bit)
		{
			SetUp();
			FirmwarePerformanceTimer.Configure(0x408, is32Bit);
			Native.Counter = is32Bit ? unchecked((int)0xFFFFFF00) : 0xFFFF00;
			Native.CounterStep = 128;
			Assert.True(ApStartupTimer.Delay(ApStartupTimer.TwoHundredMicroseconds));
			Assert.True(is32Bit ? Native.Counter >= 0 : Native.Counter > 0xFFFFFF);
		}

		[Fact]
		public void IndependentIntervalsDoNotOverwriteEachOther()
		{
			SetUp();
			Native.CounterStep = 100;
			var first = new ApStartupTimer();
			var second = new ApStartupTimer();
			Assert.True(first.Start(400));
			Assert.True(second.Start(500));
			Assert.False(first.HasElapsed());
			Assert.False(second.HasElapsed());
			Assert.True(first.HasElapsed());
			Assert.False(second.HasElapsed());
			first.Stop();
			Assert.False(first.HasElapsed());
			Assert.True(second.HasElapsed());
		}

		[Fact]
		public void MissingTimerBlocksIpiBeforeWrite()
		{
			SetUp();
			FirmwarePerformanceTimer.Configure(0, false);
			Assert.False(LocalAPIC.TrySendIpi(1, InitAssert));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_LOW));
			Assert.Equal(0u, Apic.Load32(LocalAPIC.ICR_HIGH));
		}

		[Fact]
		public void InvalidOrStalledTimerReportsFailure()
		{
			SetUp();
			var timer = new ApStartupTimer();
			Assert.False(timer.Start(0));
			Assert.False(timer.Start(0x800000));
			Native.CounterStep = 0;
			Assert.False(ApStartupTimer.Delay(ApStartupTimer.TwoHundredMicroseconds));
		}
	}
}
