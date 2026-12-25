// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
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
	private const uint StatusIdentity = 2;
	private const uint StatusPaging = 3;
	private const uint StatusOnline = 4;
	private const uint StatusManaged = 5;
	private const uint ManagedEntryOffset = 40;

	private static int onlineCount;
	private static int attemptedCount;
	private static bool startupAttempted;

	[DllImport("Mosa.Compiler.x86.Intrinsic::GetApTrampoline")]
	private static extern Pointer GetApTrampoline();

	public static void Start()
	{
		if (startupAttempted)
			return;

		startupAttempted = true;
		onlineCount = 0;
		attemptedCount = 0;

		if (!BootSettings.EnableSecondaryProcessors)
		{
			Debug.WriteLineM1("I", "smp", "startup.disabled");
			return;
		}

		if (!ProcessorTopology.TrampolinePageOwnershipVerified)
		{
			Debug.WriteLineM1("W", "smp", "trampoline.ownership_unverified");
			return;
		}

		if (!LocalAPIC.IsInitialized || !PageTable.TryGetVerifiedLocalApicMapping(out var apicMapping))
		{
			Debug.WriteLineM1("W", "smp", "apic.attachment_unavailable");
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
				Debug.WriteLine("x86.AP: unsupported xAPIC destination: ", (ulong)apicId);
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
				Debug.WriteLine("x86.AP: startup timer unavailable or stalled before IPI");
				Debug.WriteLineM1("W", "smp", "x86_startup.timer_unavailable");
				break;
			}

			attemptedCount++;
			if (!StartOneAp(index, (byte)apicId, trampolinePage, cr3, apicMapping))
			{
				CheckParkedProcessors(index);
				break;
			}
			if (!CheckParkedProcessors(index + 1))
				break;
		}

		Debug.WriteLine("x86.AP: attempted: ", (ulong)attemptedCount);
		Debug.WriteLineM1("I", "smp", "x86_startup.processors_attempted", "count", (ulong)attemptedCount);
		Debug.WriteLine("x86.AP: online (parked): ", (ulong)onlineCount);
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
		Debug.WriteLine("x86.AP: secondary scheduler enabled");
		Debug.WriteLineM1("I", "smp", "x86_scheduler.enabled");
		var entry = Intrinsic.GetDelegateMethodAddress(new System.Threading.ThreadStart(EnterManagedMode));
		if (entry.IsNull)
			Debug.Fatal();

		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			if (ProcessorTopology.GetSchedulerSlot(index) == 0)
				continue;

			var handoff = ProcessorTopology.GetStartupHandoff(index);
			if (handoff.IsNull || ReadStatus(handoff) != StatusOnline)
			{
				Debug.WriteLine("x86.AP: processor left the parked startup state");
				Debug.WriteLineM1("E", "smp", "x86_startup.parked_state_lost");
				Debug.Fatal();
			}
			handoff.Store32(ManagedEntryOffset, entry.ToInt32());
		}

		for (var attempt = 0u; BareMetal.Scheduler.StartedProcessorCount != processors; attempt++)
		{
			if (attempt >= ApStartupTimer.PollLimit)
			{
				Debug.WriteLine("x86.AP: managed scheduler startup timed out");
				Debug.WriteLineM1("E", "smp", "x86_scheduler.start_timeout");
				Debug.Fatal();
			}
			Native.Pause();
		}
	}

	private static void EnterManagedMode()
	{
		Native.SetCR3(Native.GetCR3());
		SSE.Setup();
		var state = TlbShootdown.Enter();
		try
		{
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
			TlbShootdown.RegisterProcessor();
		}
		finally
		{
			TlbShootdown.Exit(state);
		}
		BareMetal.Scheduler.Start();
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
			if (status == StatusOnline)
			{
				onlineCount++;
				ProcessorTopology.SetSchedulerSlot(index, onlineCount);
				continue;
			}

			ProcessorTopology.SetSchedulerSlot(index, 0);
			Debug.WriteLine("x86.AP: parked processor failed for APIC ID: ", (ulong)ProcessorTopology.GetApicId(index), " status: ", new Hex(status));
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
			Debug.WriteLine("x86.AP: startup resource mapping is not verified for APIC ID: ", (ulong)apicId);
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
		handoff.Store32(4, HandoffVersion);
		handoff.Store32(0, HandoffMagic);
		ReadStatus(handoff);

		if (!CheckParkedProcessors(index))
			return false;

		Debug.WriteLine("x86.AP: starting APIC ID: ", (ulong)apicId);
		Debug.WriteLineM1("I", "smp", "x86_startup.processor_starting", "apic_id", (ulong)apicId);
		if (!SendInit(apicId) || !SendStartup(apicId, trampolinePage.ToUInt32() >> 12))
		{
			Debug.WriteLine("x86.AP: startup IPI or delay failed for APIC ID: ", (ulong)apicId);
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
			Debug.WriteLine("x86.AP: parked acknowledgement failed for APIC ID: ", (ulong)apicId, " status: ", new Hex(status));
			Debug.WriteLineM1("E", "smp", "x86_startup.acknowledgement_failed", "apic_id", (ulong)apicId, "status", status);
			return false;
		}

		onlineCount++;
		Debug.WriteLine("x86.AP: parked APIC ID: ", (ulong)apicId);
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
