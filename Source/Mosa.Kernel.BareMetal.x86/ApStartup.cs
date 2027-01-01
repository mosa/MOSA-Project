// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

#pragma warning disable CA1060 // The MOSA compiler recognizes this intrinsic declaration by its import name.

internal static class ApStartup
{
	internal const uint HandoffSize = 64;
	internal const uint StackSize = 16384;
	private const uint HandoffPatchOffset = 84;
	private const uint AcknowledgementIntervals = 2;
	private const uint HandoffMagic = 0x41504D32;
	private const uint HandoffVersion = 1;
	private const uint StatusReady = 0;
	private const uint StatusOnline = 4;
	private const uint StatusManaged = 5;
	private const uint ManagedEntryOffset = 40;
	private const uint TopologyEntryOffset = 44;

	private static int onlineCount;
	private static int attemptedCount;
	private static bool startupAttempted;
	private static bool injectBeforeRegistration;
	private static bool injectAfterRegistration;
	private static bool injectMappingLockStall;
	private static bool injectStartupTimeout;
	private static bool injectLateReady;
	private static uint probeApicId;
	private static int timeoutProbeEntered;
	private static int lateProbeRelease;
	private static int registrationProbeRejected;

	[NoSafePoint]
	private static void CaptureTopology()
	{
		SSE.Setup();
		var apicId = Native.CpuIdEBX(1, 0) >> 24;
		if ((injectStartupTimeout || injectLateReady) && apicId == probeApicId)
		{
			Interlocked.Exchange(ref timeoutProbeEntered, 1);
			while (Interlocked.CompareExchange(ref lateProbeRelease, 0, 0) == 0)
				Native.Pause();
			if (injectStartupTimeout)
				ParkRejectedProcessor();
		}

		ProcessorTopologyDiscovery.CaptureCurrentProcessor();
	}

	[DllImport("Mosa.Compiler.x86.Intrinsic::GetApTrampoline")]
	private static extern Pointer GetApTrampoline();

	public static void Start()
	{
		if (startupAttempted)
			return;

		startupAttempted = true;
		onlineCount = 0;
		attemptedCount = 0;
		injectBeforeRegistration = BootOptions.IsValue("x86-ap-before-registration-test", "1");
		injectAfterRegistration = BootOptions.IsValue("x86-ap-after-registration-test", "1");
		injectMappingLockStall = BootOptions.IsValue("x86-ap-mapping-lock-stall-test", "1");
		injectStartupTimeout = BootOptions.IsValue("x86-ap-startup-timeout-test", "1");
		injectLateReady = BootOptions.IsValue("x86-ap-late-ready-test", "1");
		var injectHandoffFailure = BootOptions.IsValue("x86-ap-handoff-failure-test", "1");

		if (!BootSettings.EnableSecondaryProcessors)
		{
			Debug.WriteLineM1("I", "smp", "startup.disabled");
			return;
		}

		if (BootOptions.IsValue("x86-ap-trampoline-failure-test", "1") || !ProcessorTopology.TrampolinePageOwnershipVerified)
		{
			Debug.WriteLineM1("W", "smp", "x86_scheduler.trampoline_unavailable");
			return;
		}

		if (BootOptions.IsValue("x86-ap-preflight-failure-test", "1") || !LocalAPIC.IsInitialized || !PageTable.TryGetVerifiedLocalApicMapping(out var apicMapping))
		{
			Debug.WriteLineM1("W", "smp", "x86_scheduler.apic_or_timer_unavailable");
			return;
		}

		var cr3 = PageTable.PageDirectory;
		if (!ProcessorTopology.TrampolinePageMappingVerified || cr3.IsNull)
		{
			Debug.WriteLineM1("W", "smp", "startup.mapping_unverified");
			return;
		}

		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			if (!ProcessorTopology.IsEnabled(index) || ProcessorTopology.IsX2Apic(index))
				continue;

			var apicId = ProcessorTopology.GetApicId(index);
			if (apicId == ProcessorTopology.BootstrapApicId)
				continue;

			if (apicId >= byte.MaxValue)
			{
				Debug.WriteLineM1("W", "smp", "x86_startup.destination_unsupported", "apic_id", (ulong)apicId);
				continue;
			}

			var trampolinePage = ProcessorTopology.GetTrampolineCandidate(index);
			var address = trampolinePage.ToUInt32();
			if (address < 0x1000 || address > 0xFF000 || (address & 0xFFF) != 0 ||
				!PageTable.IsTrampolineCandidateMappingVerified(trampolinePage))
			{
				Debug.WriteLineM1("W", "smp", "x86_trampoline.candidate_unverified", "apic_id", (ulong)apicId);
				break;
			}

			if (!ApStartupTimer.Delay(ApStartupTimer.TwoHundredMicroseconds))
			{
				Debug.WriteLineM1("W", "smp", "x86_startup.timer_unavailable");
				break;
			}

			attemptedCount++;
			if (attemptedCount == 1)
				probeApicId = apicId;
			var started = StartOneAp(index, (byte)apicId, trampolinePage, cr3, apicMapping);
			var rejectHandoff = started && injectHandoffFailure && attemptedCount == 1;
			if (!started || rejectHandoff)
			{
				var handoff = ProcessorTopology.GetStartupHandoff(index);
				if (!handoff.IsNull)
					handoff.Store32(24, uint.MaxValue);
				if (attemptedCount == 1 && (injectStartupTimeout || injectLateReady))
				{
					if (Interlocked.CompareExchange(ref timeoutProbeEntered, 0, 0) == 0)
						Debug.Fatal();
					Debug.WriteLineM1("I", "smp", "x86_scheduler.timeout_probe_entered", "apic_id", (ulong)apicId);
					Interlocked.Exchange(ref lateProbeRelease, 1);
				}
				if (rejectHandoff || (attemptedCount == 1 && injectLateReady))
				{
					if (!WaitForRejection(handoff))
						Debug.Fatal();
					Debug.WriteLineM1("I", "smp", rejectHandoff ? "x86_scheduler.rejection_observed" : "x86_scheduler.late_ready_rejected", "apic_id", (ulong)apicId);
				}
				Debug.WriteLineM1("W", "smp", "x86_scheduler.processor_start_failed", "apic_id", (ulong)apicId);
			}
			if (!CheckParkedProcessors(index + 1))
				break;
		}

		Debug.WriteLineM1("I", "smp", "x86_startup.processors_attempted", "count", (ulong)attemptedCount);
		Debug.WriteLineM1("I", "smp", "x86_startup.processors_parked", "count", (ulong)onlineCount);
		ProcessorTopology.SetOnlineProcessorCount(onlineCount + 1);
	}

	public static void EnableManagedProcessors()
	{
		if (!BootSettings.EnableSecondaryProcessors)
			return;

		var processors = ProcessorTopology.OnlineProcessorCount;
		if (processors == 1)
			return;

		LocalAPIC.CalibrateSchedulerTimer();
		TlbShootdown.Initialize(processors);
		Debug.WriteLineM1("I", "smp", "x86_scheduler.enabled");
		var entry = Intrinsic.GetDelegateMethodAddress(new System.Threading.ThreadStart(EnterManagedMode));
		if (entry.IsNull)
			Debug.Fatal();

		var revoked = 0;
		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			var slot = ProcessorTopology.GetSchedulerSlot(index);
			if (slot == 0)
				continue;

			var handoff = ProcessorTopology.GetStartupHandoff(index);
			if (handoff.IsNull || ReadStatus(handoff) != StatusOnline)
			{
				if (!handoff.IsNull)
					handoff.Store32(24, uint.MaxValue);
				if (BareMetal.Scheduler.RevokeProcessorSlot(slot))
				{
					TlbShootdown.RevokeProcessor(slot);
					revoked++;
					Debug.WriteLineM1("W", "smp", "x86_scheduler.processor_revoked", "slot", (ulong)slot, "apic_id", ProcessorTopology.GetApicId(index));
				}
				continue;
			}
			handoff.Store32(ManagedEntryOffset, entry.ToInt32());
		}

		if (!WaitForManagedProcessors(processors - revoked))
		{
			for (var slot = 1; slot < processors; slot++)
			{
				if (!BareMetal.Scheduler.IsProcessorPending(slot))
					continue;

				var owner = TlbShootdown.MappingLockOwner;
				var ownerSlot = TlbShootdown.MappingLockOwnerSlot(owner);
				if (owner != 0 && (ownerSlot < 0 || ownerSlot >= processors || ownerSlot == slot))
				{
					TlbShootdown.ReportMappingLockTimeout(owner);
					Debug.Fatal();
				}

				if (!BareMetal.Scheduler.RevokeProcessorSlot(slot))
					continue;

				TlbShootdown.RevokeProcessor(slot);
				revoked++;
				var apicId = ProcessorInformation.GetTopology(slot).ApicId;
				Debug.WriteLineM1("W", "smp", "x86_scheduler.processor_revoked", "slot", (ulong)slot, "apic_id", apicId);
			}

			if ((injectBeforeRegistration || injectAfterRegistration) && revoked != 0)
			{
				for (var attempt = 0u; attempt < ApStartupTimer.PollLimit && Interlocked.CompareExchange(ref registrationProbeRejected, 0, 0) == 0; attempt++)
					Native.Pause();
				if (Interlocked.CompareExchange(ref registrationProbeRejected, 0, 0) == 0)
				{
					Debug.WriteLineM1("E", "smp", "x86_scheduler.rejection_probe_timeout");
					Debug.Fatal();
				}
				Debug.WriteLineM1("I", "smp", injectBeforeRegistration ? "x86_scheduler.before_registration_rejected" : "x86_scheduler.after_registration_rejected");
			}

			if (!WaitForManagedProcessors(processors - revoked))
			{
				Debug.WriteLineM1("E", "smp", "x86_scheduler.start_timeout");
				Debug.Fatal();
			}
		}
	}

	private static bool WaitForRejection(Pointer handoff)
	{
		for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
		{
			if (ReadStatus(handoff) == uint.MaxValue - 1)
				return true;
			Native.Pause();
		}
		return ReadStatus(handoff) == uint.MaxValue - 1;
	}

	private static bool WaitForManagedProcessors(int expected)
	{
		for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
		{
			if (BareMetal.Scheduler.StartedProcessorCount == expected)
				return true;
			Native.Pause();
		}
		return BareMetal.Scheduler.StartedProcessorCount == expected;
	}

	private static void EnterManagedMode()
	{
		Native.SetCR3(Native.GetCR3());
		SSE.Setup();
		var slot = PlatformPlug.SchedulerPlug.GetProcessorIndex();
		var registered = false;
		if (slot == 1 && injectBeforeRegistration)
		{
			while (!TlbShootdown.IsProcessorRevoked(slot))
				Native.Pause();
		}

		var state = TlbShootdown.Enter();
		try
		{
			if (slot == 1 && injectMappingLockStall)
			{
				Debug.WriteLineM1("I", "smp", "x86_scheduler.lock_probe_entered");
				while (true)
					Native.Pause();
			}

			Native.SetCR3(Native.GetCR3());
			Debug.WriteLineM1("D", "smp", "managed.entering");
			if (!LocalAPIC.IsSecondaryProcessorAttachmentValid())
			{
				Debug.WriteLineM1("E", "smp", "apic.attachment_failed");
				Debug.Fatal();
			}

			if (PageTable.TryGetVerifiedLocalApicMapping(out var apicMapping))
			{
				var apicId = apicMapping.Load32(0x20) >> 24;
				for (var index = 0; index < ProcessorTopology.Count; index++)
				{
					var handoff = ProcessorTopology.GetStartupHandoff(index);
					if (!handoff.IsNull && ProcessorTopology.GetApicId(index) == apicId)
						handoff.Store32(24, StatusManaged);
				}
			}

			IDT.SetupProcessor();
			Native.Cli();
			LocalAPIC.StartSchedulerTimer();
			registered = TlbShootdown.RegisterProcessor();
		}
		finally
		{
			TlbShootdown.Exit(state);
		}

		if (!registered)
		{
			if (slot == 1 && injectBeforeRegistration)
				Interlocked.Exchange(ref registrationProbeRejected, 1);
			ParkRejectedProcessor();
		}

		if (slot == 1 && injectAfterRegistration)
		{
			while (!TlbShootdown.IsProcessorRevoked(slot))
			{
				TlbShootdown.ServicePending();
				Native.Pause();
			}
		}

		if (!BareMetal.Scheduler.TryStart())
		{
			while (!TlbShootdown.IsProcessorRevoked(slot))
			{
				TlbShootdown.ServicePending();
				Native.Pause();
			}

			if (slot == 1 && injectAfterRegistration)
				Interlocked.Exchange(ref registrationProbeRejected, 1);
			ParkRejectedProcessor();
		}
	}

	[NoSafePoint]
	private static void ParkRejectedProcessor()
	{
		Native.Cli();
		while (true)
			Native.Hlt();
	}

	private static bool CheckParkedProcessors(int exclusiveIndex)
	{
		var allParked = true;
		onlineCount = 0;
		for (var index = 0; index < exclusiveIndex; index++)
		{
			var handoff = ProcessorTopology.GetStartupHandoff(index);
			if (handoff.IsNull)
				continue;

			var status = ReadStatus(handoff);
			if (status >= uint.MaxValue - 1)
			{
				if (ProcessorTopology.GetSchedulerSlot(index) != 0)
					Debug.WriteLineM1("W", "smp", "x86_scheduler.processor_start_failed", "apic_id", (ulong)ProcessorTopology.GetApicId(index));
				ProcessorTopology.SetSchedulerSlot(index, 0);
				continue;
			}

			if (status == StatusOnline)
			{
				onlineCount++;
				ProcessorTopology.SetSchedulerSlot(index, onlineCount);
				continue;
			}

			ProcessorTopology.SetSchedulerSlot(index, 0);
			Debug.WriteLineM1("E", "smp", "x86_startup.parked_failed", "apic_id", (ulong)ProcessorTopology.GetApicId(index), "status", status);
			allParked = false;
		}

		return allParked;
	}

	private static bool StartOneAp(int index, byte apicId, Pointer trampolinePage, Pointer cr3, Pointer apicMapping)
	{
		var handoff = AllocateAligned(HandoffSize, 16);
		var stackLow = AllocateAligned(StackSize, 16);
		var stackTop = stackLow + StackSize;
		if (handoff.IsNull || stackLow.IsNull || stackTop.ToUInt32() <= stackLow.ToUInt32())
		{
			Debug.WriteLineM1("E", "smp", "x86_startup.allocation_failed", "apic_id", (ulong)apicId);
			return false;
		}

		if (!PageTable.IsStartupRangeIdentityMapped(cr3, Page.Size) ||
			!PageTable.IsStartupRangeIdentityMapped(PageTable.PageTables, PageTable.PageTableCount * Page.Size) ||
			!PageTable.IsStartupRangeIdentityMapped(handoff, HandoffSize) ||
			!PageTable.IsStartupRangeIdentityMapped(stackLow, StackSize) ||
			!PageTable.HasNoStartupAliases(trampolinePage, handoff, stackLow))
		{
			Debug.WriteLineM1("E", "smp", "x86_startup.resource_mapping_unverified", "apic_id", (ulong)apicId);
			return false;
		}

		ProcessorTopology.SetStartupResources(index, handoff, stackLow);
		PageTable.ProtectStartupMappings();
		CopyTrampoline(trampolinePage, handoff);

		handoff.Clear(HandoffSize);
		handoff.Store32(8, apicId);
		handoff.Store32(12, cr3.ToUInt32());
		handoff.Store32(16, stackLow.ToUInt32());
		handoff.Store32(20, stackTop.ToUInt32());
		handoff.Store32(24, StatusReady);
		handoff.Store32(28, apicMapping.ToUInt32());
		handoff.Store32(32, apicId);
		handoff.Store32(36, trampolinePage.ToUInt32());
		var topologyEntry = Intrinsic.GetDelegateMethodAddress(new System.Threading.ThreadStart(CaptureTopology));
		if (topologyEntry.IsNull)
			Debug.Fatal();
		handoff.Store32(TopologyEntryOffset, topologyEntry.ToUInt32());
		handoff.Store32(4, HandoffVersion);
		handoff.Store32(0, HandoffMagic);
		ReadStatus(handoff);

		if (!CheckParkedProcessors(index))
			return false;

		Debug.WriteLineM1("I", "smp", "x86_startup.processor_starting", "apic_id", (ulong)apicId);
		if (!SendInit(apicId) || !SendStartup(apicId, trampolinePage.ToUInt32() >> 12))
		{
			Debug.WriteLineM1("E", "smp", "x86_startup.ipi_or_delay_failed", "apic_id", (ulong)apicId);
			return false;
		}

		var status = ReadStatus(handoff);
		for (var interval = 0u; interval < AcknowledgementIntervals && status != StatusOnline && status != uint.MaxValue; interval++)
		{
			var timer = new ApStartupTimer();
			if (!timer.Start(ApStartupTimer.FiftyMilliseconds))
			{
				Debug.WriteLineM1("E", "smp", "acknowledgement.timer_unavailable");
				return false;
			}

			var elapsed = false;
			for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
			{
				status = ReadStatus(handoff);
				if (status == StatusOnline || status == uint.MaxValue)
					break;
				if (timer.HasElapsed())
				{
					elapsed = true;
					break;
				}
				Native.Pause();
			}
			timer.Stop();
			if (!elapsed && status != StatusOnline && status != uint.MaxValue)
			{
				Debug.WriteLineM1("E", "smp", "acknowledgement.timer_stalled");
				return false;
			}
		}

		if (status != StatusOnline)
		{
			Debug.WriteLineM1("E", "smp", "x86_startup.acknowledgement_failed", "apic_id", (ulong)apicId, "status", status);
			return false;
		}

		onlineCount++;
		Debug.WriteLineM1("I", "smp", "x86_startup.processor_parked", "apic_id", (ulong)apicId);
		return true;
	}

	// A locked read also prevents the compiler and processor from moving handoff writes past publication.
	private static uint ReadStatus(Pointer handoff)
		=> unchecked((uint)Native.CmpXChgLoad32((handoff + 24).ToInt32(), 0, 0));

	private static bool SendInit(byte apicId)
	{
		var initAssert = LocalAPIC.IPI_DELIVERY_MODE_INIT | LocalAPIC.IPI_LEVEL_ASSERT | LocalAPIC.IPI_TRIGGER_LEVEL;
		if (!LocalAPIC.TrySendIpi(apicId, initAssert))
			return false;

		if (!ApStartupTimer.Delay(ApStartupTimer.TenMilliseconds) ||
			!LocalAPIC.TrySendIpi(apicId, LocalAPIC.IPI_DELIVERY_MODE_INIT))
			return false;

		return ApStartupTimer.Delay(ApStartupTimer.TenMilliseconds);
	}

	private static bool SendStartup(byte apicId, uint vector)
	{
		if (!LocalAPIC.TrySendIpi(apicId, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | vector) ||
			!ApStartupTimer.Delay(ApStartupTimer.TwoHundredMicroseconds) ||
			!LocalAPIC.TrySendIpi(apicId, LocalAPIC.IPI_DELIVERY_MODE_STARTUP | vector))
			return false;

		return ApStartupTimer.Delay(ApStartupTimer.TwoHundredMicroseconds);
	}

	private static Pointer AllocateAligned(uint size, uint alignment)
	{
		var allocated = InitialGCMemory.AllocateMemory(size + alignment - 1);
		var address = (allocated.ToUInt32() + alignment - 1) & ~(alignment - 1);
		return new Pointer(address);
	}

	private static void CopyTrampoline(Pointer destination, Pointer handoff)
	{
		var source = GetApTrampoline();
		for (var index = 0u; index < 512; index++)
			destination.Store8(index, source.Load8(index));

		destination.Store32(HandoffPatchOffset, handoff.ToUInt32());
	}
}
