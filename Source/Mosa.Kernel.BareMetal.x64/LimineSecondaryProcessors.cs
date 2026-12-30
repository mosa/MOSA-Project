// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

public static class LimineSecondaryProcessors
{
	private const uint PollLimit = 20000000;
	private const int ParallelIterations = 4096;
	private const uint HandoffSize = 64;
	private const uint StackSize = 4 * 4096;
	private static ulong trampolinePhysical;
	private static Pointer firstQuarantineStack;
	private static bool quarantineProtected;
	private static int managedProbeId;
	private static bool managedProbeInjectFailure;
	private static bool managedInterruptProbe;
	private static bool managedMtrrProbe;
	private static ulong managedMtrrAddress;
	private static ulong managedMtrrPat;
	private static byte managedMtrrType;
	private static bool managedApicRegisterProbe;
	private static bool managedApicRegisterInjectFailure;
	private static bool managedIpiProbe;
	private static Pointer managedApicMapping;
	private static ulong managedApicRoot;
	private static ulong managedApicPagingMode;
	private static uint[] managedApicRouting;
	private static ulong managedContainmentIdtr;
	private static bool managedParallelProbe;
	private static bool parallelInjectFailure;
	private static int[] processorSlots;
	private static int[] parallelSlotClaims;
	private static int[] parallelPublishedValues;
	private static int[] parallelReady;
	private static int[] parallelCompleted;
	private static ulong[] parallelContainmentIdtrs;
	private static int parallelGate;
	private static int parallelEntered;
	private static int parallelPublished;
	private static int parallelParticipants;
	private static int parallelCounter;
	private static int parallelFailure;

	private static class NativeMethods
	{
		[DllImport("Mosa.Compiler.x64.Intrinsic::GetLimineApTrampoline")]
		internal static extern Pointer GetLimineApTrampoline();
	}

	public static bool IsRequested => LimineBoot.SmpRequested;

	public static bool IsAvailable { get; private set; }

	public static int ParkedCount { get; private set; }

	public static int QuarantinedCount { get; private set; }

	public static int ManagedProbeCount { get; private set; }

	public static int ParallelProbeCount { get; private set; }

	internal static void ProtectStartupResources(ulong physical, Pointer stack)
	{
		trampolinePhysical = physical;
		firstQuarantineStack = stack;
		quarantineProtected = true;
	}

	[NoSafePoint]
	internal static bool IsQuarantineRangeProtected(ulong start, ulong size)
	{
		if (!quarantineProtected)
			return false;
		return BootloaderMemoryRange.OverlapsOrInvalid(start, size, LimineBoot.BootReserveAddress, LimineBoot.BootReservedSize) ||
			BootloaderMemoryRange.OverlapsOrInvalid(start, size, trampolinePhysical, Page.Size);
	}

	public static bool TestBootloaderFrameProtection()
	{
		if (!IsAvailable || !LimineBoot.TryGetSmpResponse(out var response))
			return false;
		var physical = response.ToUInt64() - LimineBoot.DirectMapOffset;
		var page = new Pointer(physical & ~0xFFFUL);
		if (!Platform.IsPageFrameReleaseProtected(page, 1))
			return false;

		var allocated = PageFrameAllocator.Allocate();
		if (allocated.IsNull)
			return false;
		var available = !Platform.IsPageFrameReleaseProtected(allocated, 1);
		var normalMapping = LimineBoot.GetVirtualAddressFromPhysical(allocated);
		var aliasBit = (Native.GetCR4() & (1UL << 12)) != 0 ? 57 : 48;
		var nonCanonicalAlias = new Pointer(response.ToUInt64() ^ (1UL << aliasBit));
		var mappingsProtected =
			PageTable.IsWritableRange(response, 32) &&
			!PageTable.IsWritableRange(response, 0) &&
			!PageTable.IsWritableRange(new Pointer(ulong.MaxValue - 7), 16) &&
			!PageTable.IsWritableRange(nonCanonicalAlias, 32) &&
			!PageTable.CanChangeBootloaderMapping(response, Pointer.Zero, false) &&
			!PageTable.CanChangeBootloaderMapping(response, allocated, true) &&
			!PageTable.CanChangeBootloaderMapping(nonCanonicalAlias, Pointer.Zero, false) &&
			!PageTable.CanChangeBootloaderMapping(nonCanonicalAlias, allocated, true) &&
			!PageTable.CanChangeBootloaderMapping(normalMapping, page, true) &&
			PageTable.CanChangeBootloaderMapping(normalMapping, allocated, true);
		if (quarantineProtected && !firstQuarantineStack.IsNull)
		{
			mappingsProtected &= PageTable.IsWritableRange(firstQuarantineStack, StackSize) &&
				PageTable.TryGetPhysicalAddressFromVirtual(firstQuarantineStack, out var stackPhysical) &&
				Platform.IsPageFrameReleaseProtected(stackPhysical, StackSize / Page.Size) &&
				Platform.IsPageFrameReleaseProtected(new Pointer(trampolinePhysical), 1) &&
				!PageTable.CanChangeBootloaderMapping(firstQuarantineStack, Pointer.Zero, false) &&
				!PageTable.CanChangeBootloaderMapping(normalMapping, stackPhysical, true) &&
				!PageTable.CanChangeBootloaderMapping(normalMapping, new Pointer(trampolinePhysical), true);
		}
		if (available)
			PageFrameAllocator.Release(allocated, 1);
		return available && mappingsProtected;
	}

	public static void TestProtectedMappingFailure()
	{
		var response = Pointer.Zero;
		if (!IsAvailable || !LimineBoot.TryGetSmpResponse(out response))
		{
			Debug.WriteLineM1("E", "smp", "probe.protected_mapping_response_required");
			Debug.Fatal();
		}
		PageTable.MapVirtualAddressToPhysical(new Pointer(response.ToUInt64() & ~0xFFFUL), Pointer.Zero, false);
	}

	public static void TestNonCanonicalMappingFailure()
	{
		var response = Pointer.Zero;
		if (!IsAvailable || !LimineBoot.TryGetSmpResponse(out response))
		{
			Debug.WriteLineM1("E", "smp", "probe.noncanonical_mapping_response_required");
			Debug.Fatal();
		}
		var aliasBit = (Native.GetCR4() & (1UL << 12)) != 0 ? 57 : 48;
		var address = (response.ToUInt64() ^ (1UL << aliasBit)) & ~0xFFFUL;
		PageTable.MapVirtualAddressToPhysical(new Pointer(address), Pointer.Zero, false);
	}

	public static void TestProtectedFrameFailure()
	{
		var response = Pointer.Zero;
		if (!IsAvailable || !LimineBoot.TryGetSmpResponse(out response))
		{
			Debug.WriteLineM1("E", "smp", "probe.protected_frame_response_required");
			Debug.Fatal();
		}
		var physical = response.ToUInt64() - LimineBoot.DirectMapOffset;
		PageFrameAllocator.Release(new Pointer(physical & ~0xFFFUL), 1);
	}

	internal static void Inspect()
	{
		IsAvailable = false;
		ParkedCount = 0;
		QuarantinedCount = 0;
		ManagedProbeCount = 0;
		ParallelProbeCount = 0;
		managedParallelProbe = false;
		processorSlots = null;
		ApStartup.InitializeBootstrapTopology((uint)(Native.CpuIdRBX(1, 0) >> 24));
		BiosInformation.Report();
		var quarantineRequested = BootOptions.IsValue("x64-ap-quarantine", "1");
		var inventoryRequested = BootOptions.IsValue("x64-ap-inventory-test", "1");
		var managedRequested = BootOptions.IsValue("x64-ap-managed-test", "1");
		var parallelRequested = BootOptions.IsValue("x64-ap-parallel-test", "1");
		var parallelFailureRequested = BootOptions.IsValue("x64-ap-parallel-failure-test", "1");
		var managedFailureRequested = BootOptions.IsValue("x64-ap-managed-failure-test", "1");
		var interruptRequested = BootOptions.IsValue("x64-ap-interrupt-test", "1");
		var mtrrRequested = BootOptions.IsValue("x64-ap-mtrr-test", "1");
		var mtrrFailureRequested = BootOptions.IsValue("x64-ap-mtrr-failure-test", "1");
		var apicRegisterRequested = BootOptions.IsValue("x64-ap-apic-register-test", "1");
		var apicFailureRequested = BootOptions.IsValue("x64-ap-apic-register-failure-test", "1");
		var ipiRequested = BootOptions.IsValue("x64-ap-ipi-test", "1");
		var ipiFailureRequested = BootOptions.IsValue("x64-ap-ipi-failure-test", "1");
		var ipiLateRequested = BootOptions.IsValue("x64-ap-ipi-late-test", "1");
		var ipiPreflightRequested = BootOptions.IsValue("x64-ap-ipi-preflight-failure-test", "1");
		var ipiCleanupRequested = BootOptions.IsValue("x64-ap-ipi-cleanup-failure-test", "1");
		var tlbRequested = BootOptions.IsValue("x64-ap-tlb-test", "1");
		var tlbFailureRequested = BootOptions.IsValue("x64-ap-tlb-failure-test", "1");
		var timerRequested = BootOptions.IsValue("x64-ap-timer-test", "1");
		var schedulerRequested = BootSettings.EnableSecondaryProcessors &&
			(BootOptions.IsValue("experimental-secondary-scheduler", "1") || (!quarantineRequested && !inventoryRequested));
		var debugWasEnabled = Debug.IsEnabled;
		if (quarantineRequested || managedRequested || managedFailureRequested || interruptRequested || mtrrRequested || schedulerRequested)
			Debug.Enable();
		if ((inventoryRequested && (quarantineRequested || !IsRequested || !BootSettings.EnableSecondaryProcessors)) ||
			(schedulerRequested && (inventoryRequested || quarantineRequested || !IsRequested || !BootSettings.EnableSecondaryProcessors)) ||
			(managedRequested && !quarantineRequested) || ((managedFailureRequested || interruptRequested || mtrrRequested || parallelRequested) && !managedRequested) ||
			(mtrrFailureRequested && !mtrrRequested) || (apicRegisterRequested && (!mtrrRequested || mtrrFailureRequested || managedFailureRequested)) ||
			(apicFailureRequested && !apicRegisterRequested) || (parallelFailureRequested && !parallelRequested) ||
			(ipiRequested && (!apicRegisterRequested || apicFailureRequested)) ||
			((ipiFailureRequested || ipiLateRequested || ipiPreflightRequested || ipiCleanupRequested) && !ipiRequested) ||
			(ipiFailureRequested && (ipiLateRequested || ipiPreflightRequested || ipiCleanupRequested)) ||
			(ipiLateRequested && (ipiPreflightRequested || ipiCleanupRequested)) || (ipiPreflightRequested && ipiCleanupRequested) ||
			(tlbRequested && (!ipiRequested || ipiFailureRequested || ipiLateRequested || ipiPreflightRequested || ipiCleanupRequested)) ||
			(tlbFailureRequested && !tlbRequested) ||
			(timerRequested && (!ipiRequested || ipiFailureRequested || ipiLateRequested || ipiPreflightRequested || ipiCleanupRequested || tlbFailureRequested)) ||
			(parallelRequested && (managedFailureRequested || mtrrRequested)))
		{
			Debug.Enable();
			Debug.WriteLineM1("E", "smp", "probe.managed_quarantine_required");
			Debug.Fatal();
		}
		if (!IsRequested || !BootSettings.EnableSecondaryProcessors)
		{
			if (quarantineRequested)
			{
				Debug.WriteLine("x64.AP: quarantine requires an enabled Limine SMP request");
				Debug.WriteLineM1("E", "smp", "quarantine.request_required");
				Debug.Fatal();
			}
			if (!BootSettings.EnableSecondaryProcessors)
			{
				Debug.WriteLine("x64.AP: startup disabled by secondary-processors=0");
				Debug.WriteLineM1("I", "smp", "x64_startup.disabled");
			}
			return;
		}

		var inventory = AcpiProcessorDiscovery.Inventory;
		if (inventory == null || !LimineBoot.TryGetSmpResponse(out var response) || response.Load64() != 0 || response.Load32(8) != 0)
		{
			Debug.WriteLineM1("E", "smp", "limine.response_or_inventory_unavailable");
			if (quarantineRequested || schedulerRequested) Debug.Fatal();
			return;
		}

		var bspId = response.Load32(12);
		var cpuCount = response.Load64(16);
		var cpuArray = response.Load64(24);
		var currentId = (uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF;
		if (bspId != currentId || cpuCount == 0 || cpuCount > 255 || (cpuArray & 7) != 0 ||
			!LimineBoot.TryGetBootloaderRange(cpuArray, (uint)cpuCount * 8, out var cpus))
		{
			Debug.WriteLineM1("E", "smp", "limine.processor_array_invalid");
			if (quarantineRequested || schedulerRequested) Debug.Fatal();
			return;
		}
		if (apicRegisterRequested && cpuCount < 2)
		{
			Debug.WriteLineM1("E", "smp", "probe.apic_secondary_required");
			Debug.Fatal();
		}
		if (tlbFailureRequested && cpuCount < 3)
		{
			Debug.WriteLineM1("E", "smp", "probe.tlb_secondaries_required");
			Debug.Fatal();
		}

		var ids = new bool[255];
		var processorIds = new uint[(int)cpuCount];
		var foundBsp = false;
		for (var index = 0u; index < cpuCount; index++)
		{
			var address = cpus.Load64(index * 8);
			if ((address & 7) != 0 || !LimineBoot.TryGetBootloaderRange(address, 32, out var info) ||
				!PageTable.IsWritableRange(info, 32))
			{
				Debug.WriteLineM1("E", "smp", "limine.processor_record_inaccessible");
				if (quarantineRequested || schedulerRequested) Debug.Fatal();
				return;
			}
			var id = info.Load32(4);
			if (!LimineProcessorValidator.TryAdd(inventory.Processors, ids, id, info.Load32(), info.Load64(16)))
			{
				Debug.WriteLineM1("E", "smp", "limine.processor_record_invalid");
				if (quarantineRequested || schedulerRequested) Debug.Fatal();
				return;
			}
			processorIds[index] = id;
			if (id == bspId)
				foundBsp = true;
		}
		if (!foundBsp)
		{
			Debug.WriteLineM1("E", "smp", "limine.bsp_missing");
			if (quarantineRequested || schedulerRequested) Debug.Fatal();
			return;
		}

		if (!LimineProcessorValidator.TryBuildSlotMap(processorIds, bspId, out var slotMap))
		{
			Debug.WriteLineM1("E", "smp", "limine.slot_map_invalid");
			if (quarantineRequested || schedulerRequested) Debug.Fatal();
			return;
		}
		processorSlots = slotMap;
		for (var index = 0; index < processorIds.Length; index++)
		{
			var slot = LimineProcessorValidator.GetSlot(processorSlots, processorIds[index]);
			if (slot < 0 || slot >= processorIds.Length || (processorIds[index] == bspId) != (slot == 0))
			{
				Debug.WriteLineM1("E", "smp", "limine.slot_verification_failed", "apic_id", (ulong)processorIds[index]);
				if (quarantineRequested || schedulerRequested) Debug.Fatal();
				return;
			}
		}
		ParkedCount = (int)cpuCount - 1;
		IsAvailable = true;
		Debug.WriteLineM1("I", "smp", "limine.processors_parked", "count", (ulong)ParkedCount);
		if (schedulerRequested)
		{
			if (cpuCount > 1)
				ApStartup.Start(cpus, cpuCount, bspId, processorSlots);
			else
				Debug.WriteLineM1("I", "smp", "startup.no_secondaries");
			if (!debugWasEnabled)
				Debug.Disable();
		}
		else if (quarantineRequested)
		{
			Quarantine(cpus, cpuCount, bspId);
			if (!debugWasEnabled)
				Debug.Disable();
		}
		else
			Debug.WriteLineM1("I", "smp", "startup.none_released");
	}

	private static void Quarantine(Pointer cpus, ulong count, uint bspId)
	{
		var entry = NativeMethods.GetLimineApTrampoline();
		var entryPhysical = Pointer.Zero;
		if (entry.IsNull || !PageTable.TryGetPhysicalAddressFromVirtual(entry, out entryPhysical) ||
			!PageTable.IsExecutableAddress(entry) || !PageTable.IsExecutableAddress(entry + 159))
		{
			Debug.WriteLineM1("E", "smp", "quarantine.trampoline_unavailable");
			Debug.Fatal();
		}
		trampolinePhysical = entryPhysical.ToUInt64() & ~0xFFFUL;
		if ((entry.ToUInt64() & 0xFFFUL) > Page.Size - 160)
		{
			Debug.WriteLineM1("E", "smp", "quarantine.trampoline_crosses_page");
			Debug.Fatal();
		}

		var idt = BootPageAllocator.AllocatePage();
		var handoffs = BootPageAllocator.AllocatePages((uint)((count * HandoffSize + Page.Size - 1) / Page.Size));
		var stackAllocation = BootPageAllocator.AllocatePages((uint)count * (StackSize / Page.Size) + StackSize / Page.Size - 1);
		var stacks = new Pointer((stackAllocation.ToUInt64() + StackSize - 1) & ~((ulong)StackSize - 1));
		if (!PageTable.IsWritableRange(idt, Page.Size) || !PageTable.IsWritableRange(handoffs, (uint)count * HandoffSize) ||
			!PageTable.IsWritableRange(stacks, (uint)count * StackSize))
		{
			Debug.WriteLineM1("E", "smp", "quarantine.resources_not_writable");
			Debug.Fatal();
		}
		var exception = entry.ToUInt64() + 128;
		for (var index = 0u; index < 256; index++)
		{
			var gate = idt + index * 16;
			gate.Store16(0, (ushort)exception);
			gate.Store16(2, 0x28);
			gate.Store8(4, 0);
			gate.Store8(5, 0x8E);
			gate.Store16(6, (ushort)(exception >> 16));
			gate.Store32(8, (uint)(exception >> 32));
			gate.Store32(12, 0);
		}
		quarantineProtected = true;
		var testIdentityFailure = BootOptions.IsValue("x64-ap-identity-failure-test", "1");
		var testTimeout = BootOptions.IsValue("x64-ap-timeout-test", "1");
		var testException = BootOptions.IsValue("x64-ap-exception-test", "1");
		var testManaged = BootOptions.IsValue("x64-ap-managed-test", "1");
		managedParallelProbe = BootOptions.IsValue("x64-ap-parallel-test", "1");
		parallelInjectFailure = BootOptions.IsValue("x64-ap-parallel-failure-test", "1");
		if (managedParallelProbe)
		{
			if (count < 2)
			{
				Debug.WriteLineM1("E", "smp", "probe.parallel_secondary_required");
				Debug.Fatal();
			}
			parallelSlotClaims = new int[(int)count];
			parallelSlotClaims[0] = 1;
			parallelPublishedValues = new int[(int)count];
			parallelReady = new int[255];
			parallelCompleted = new int[255];
			parallelContainmentIdtrs = new ulong[255];
			parallelGate = 0;
			parallelEntered = 0;
			parallelPublished = 0;
			parallelParticipants = (int)count;
			parallelCounter = 0;
			parallelFailure = 0;
		}
		managedProbeInjectFailure = BootOptions.IsValue("x64-ap-managed-failure-test", "1");
		managedInterruptProbe = BootOptions.IsValue("x64-ap-interrupt-test", "1");
		managedMtrrProbe = BootOptions.IsValue("x64-ap-mtrr-test", "1");
		managedApicRegisterProbe = BootOptions.IsValue("x64-ap-apic-register-test", "1");
		managedApicRegisterInjectFailure = BootOptions.IsValue("x64-ap-apic-register-failure-test", "1");
		managedIpiProbe = BootOptions.IsValue("x64-ap-ipi-test", "1");
		var injectIpiFailure = BootOptions.IsValue("x64-ap-ipi-failure-test", "1");
		var delayIpi = BootOptions.IsValue("x64-ap-ipi-late-test", "1");
		var injectPreflightFailure = BootOptions.IsValue("x64-ap-ipi-preflight-failure-test", "1");
		var injectCleanupFailure = BootOptions.IsValue("x64-ap-ipi-cleanup-failure-test", "1");
		var testTlb = BootOptions.IsValue("x64-ap-tlb-test", "1");
		var injectTlbFailure = BootOptions.IsValue("x64-ap-tlb-failure-test", "1");
		var testTimer = BootOptions.IsValue("x64-ap-timer-test", "1");
		var tlbAddress = Pointer.Zero;
		var tlbOldFrame = Pointer.Zero;
		var tlbNewFrame = Pointer.Zero;
		if (testTlb)
		{
			var pages = VirtualPageAllocator.ReservePages(3);
			tlbOldFrame = VirtualPageAllocator.Allocate(pages);
			tlbNewFrame = VirtualPageAllocator.Allocate(pages + Page.Size);
			pages.Store32(0, ApIpiProbe.TlbOldValue);
			(pages + Page.Size).Store32(0, injectTlbFailure ? ApIpiProbe.TlbNewValue ^ 1u : ApIpiProbe.TlbNewValue);
			tlbAddress = pages + 2 * Page.Size;
		}
		if (managedApicRegisterProbe)
			managedApicRouting = new uint[7];
		if (managedApicRegisterInjectFailure)
		{
			Debug.WriteLine("x64.AP: APIC register identity failure probe");
			Debug.WriteLineM1("D", "smp", "probe.apic_identity_failure_requested");
		}
		if (injectIpiFailure)
			Debug.WriteLineM1("D", "smp", "probe.ipi_failure_after_acknowledgement");
		if (managedMtrrProbe)
		{
			byte type = 0;
			if (!LocalAPIC.TryInspectBootstrap(out var physical, out var pat) || !LocalAPIC.TryInspectMtrr(out type))
			{
				Debug.WriteLineM1("E", "smp", "probe.bsp_mtrr_unavailable");
				Debug.Fatal();
			}
			managedMtrrAddress = physical;
			managedMtrrPat = pat;
			managedMtrrType = type;
		}
		if (BootOptions.IsValue("x64-ap-mtrr-failure-test", "1"))
		{
			managedMtrrPat ^= 1UL;
			Debug.WriteLine("x64.AP: MTRR comparison failure probe");
			Debug.WriteLineM1("D", "smp", "probe.mtrr_failure_requested");
		}
		if ((testIdentityFailure && (testTimeout || testException || testManaged)) ||
			(testTimeout && (testException || testManaged)) || (testException && testManaged))
		{
			Debug.WriteLineM1("E", "smp", "probe.quarantine_incompatible");
			Debug.Fatal();
		}
		var managedEntry = testManaged ? Intrinsic.GetDelegateMethodAddress(managedParallelProbe ? new Action(ParallelManagedProbe) : new Action(ManagedProbe)) : Pointer.Zero;
		if (testManaged && (managedEntry.IsNull || !PageTable.IsExecutableAddress(managedEntry)))
		{
			Debug.WriteLineM1("E", "smp", "probe.managed_entry_not_executable");
			Debug.Fatal();
		}
		if (testIdentityFailure)
		{
			Debug.WriteLine("x64.AP: quarantine identity failure probe");
			Debug.WriteLineM1("D", "smp", "probe.quarantine_identity_failure_requested");
		}
		if (testTimeout)
		{
			Debug.WriteLine("x64.AP: quarantine timeout probe");
			Debug.WriteLineM1("D", "smp", "probe.quarantine_timeout_requested");
		}
		if (testException)
		{
			Debug.WriteLine("x64.AP: quarantine exception probe");
			Debug.WriteLineM1("D", "smp", "probe.quarantine_exception_requested");
		}
		if (managedProbeInjectFailure)
		{
			Debug.WriteLine("x64.AP: managed identity failure probe");
			Debug.WriteLineM1("D", "smp", "probe.managed_identity_failure_requested");
		}
		for (var index = 0u; index < count; index++)
		{
			var info = new Pointer(cpus.Load64(index * 8));
			var id = info.Load32(4);
			if (id == bspId)
				continue;
			CheckQuarantined(cpus, handoffs, index, bspId);
			var handoff = handoffs + index * HandoffSize;
			var stack = stacks + index * StackSize;
			var stackTop = stack + StackSize;
			if (firstQuarantineStack.IsNull)
				firstQuarantineStack = stack;
			stack.Store64(0, handoff.ToUInt64());
			handoff.Store16(0, 4095);
			handoff.Store64(2, idt.ToUInt64());
			handoff.Store32(16, 0);
			handoff.Store32(20, testIdentityFailure ? id ^ 1u : id);
			handoff.Store32(24, testException ? 1u : 0u);
			handoff.Store32(28, 0);
			handoff.Store64(32, stackTop.ToUInt64());
			handoff.Store64(40, 0UL);
			handoff.Store64(48, managedEntry.ToUInt64());
			managedProbeId = 0;
			managedContainmentIdtr = handoff.ToUInt64();
			if (managedParallelProbe)
				parallelContainmentIdtrs[id] = handoff.ToUInt64();
			if (testTlb)
				PageTable.MapVirtualAddressToPhysical(tlbAddress, tlbOldFrame);
			var mappingState = 0u;
			if (managedApicRegisterProbe)
			{
				if (!PageTable.TryBeginSecondaryApicProbe(managedMtrrAddress, managedMtrrPat, managedMtrrType,
					out var mapping, out mappingState, out var root, out var pagingMode))
				{
					Debug.WriteLineM1("E", "smp", "probe.apic_mapping_audit_failed");
					Debug.Fatal();
				}
				managedApicMapping = mapping;
				managedApicRoot = root;
				managedApicPagingMode = pagingMode;
				if (managedIpiProbe && !ApIpiProbe.Prepare(mapping, id, delayIpi, injectPreflightFailure, injectCleanupFailure, tlbAddress, tlbNewFrame, testTimer))
				{
					Debug.WriteLineM1("E", "smp", "probe.ipi_sender_preparation_failed");
					Debug.Fatal();
				}
			}
			info.Store64(24, handoff.ToUInt64());
			Debug.WriteLine("x64.AP: releasing APIC ID: ", (ulong)id);
			Debug.WriteLineM1("I", "smp", "quarantine.processor_releasing", "apic_id", (ulong)id);
			if (!testTimeout && Native.CmpXChgLoad64((info + 16).ToInt64(), entry.ToInt64(), 0) != 0)
			{
				Debug.WriteLineM1("E", "smp", "quarantine.entry_already_published");
				Debug.Fatal();
			}
			var status = 0;
			var pollLimit = testTimeout ? 10000u : PollLimit;
			for (var attempt = 0u; attempt < pollLimit && status == 0; attempt++)
			{
				status = Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0);
				Native.Pause();
			}
			if (status != 1 && (!testManaged || status != 2))
			{
				if (status == 0)
				{
					Debug.WriteLine("x64.AP: quarantine acknowledgement timed out for APIC ID: ", (ulong)id);
					Debug.WriteLineM1("E", "smp", "quarantine.acknowledgement_timeout", "apic_id", (ulong)id);
				}
				else
				{
					Debug.WriteLine("x64.AP: quarantine acknowledgement failed for APIC ID: ", (ulong)id);
					Debug.WriteLineM1("E", "smp", "quarantine.acknowledgement_failed", "apic_id", (ulong)id);
				}
				Debug.Fatal();
			}
			if (handoff.Load64(40) != stackTop.ToUInt64())
			{
				Debug.WriteLineM1("E", "smp", "quarantine.stack_mismatch", "apic_id", (ulong)id);
				Debug.Fatal();
			}
			QuarantinedCount++;
			if (managedParallelProbe)
			{
				for (var attempt = 0u; attempt < PollLimit && Interlocked.CompareExchange(ref parallelReady[id], 0, 0) == 0 &&
					Interlocked.CompareExchange(ref parallelFailure, 0, 0) == 0; attempt++)
					Native.Pause();
				if (Interlocked.CompareExchange(ref parallelReady[id], 0, 0) != 1 ||
					Interlocked.CompareExchange(ref parallelFailure, 0, 0) != 0 ||
					Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0) != 1)
				{
					Debug.WriteLine("x64.AP: parallel managed readiness failed for APIC ID: ", (ulong)id);
					Debug.WriteLineM1("E", "smp", "probe.parallel_readiness_failed", "apic_id", (ulong)id);
					Debug.WriteLineM1("E", "smp", "probe.parallel_mapped_slot", "value", (ulong)(uint)LimineProcessorValidator.GetSlot(processorSlots, id));
					Debug.WriteLineM1("E", "smp", "probe.parallel_failure", "value", (ulong)(uint)Interlocked.CompareExchange(ref parallelFailure, 0, 0));
					Debug.WriteLineM1("E", "smp", "probe.handoff_status", "value", (ulong)(uint)Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0));
					Debug.Fatal();
				}
			}
			else if (testManaged)
			{
				if (managedIpiProbe && !ApIpiProbe.Send(injectIpiFailure))
				{
					if (injectPreflightFailure && ApIpiProbe.PreflightFailureObserved())
					{
						Debug.WriteLine("x64.AP: unmasked LVT rejected before IPI send");
						Debug.WriteLineM1("E", "smp", "probe.unmasked_lvt_rejected");
					}
					if (injectTlbFailure)
					{
						for (var attempt = 0u; attempt < PollLimit && !ApIpiProbe.TlbFailureObserved(); attempt++)
							Native.Pause();
						if (ApIpiProbe.TlbFailureObserved())
						{
							Debug.WriteLine("x64.AP: TLB replacement mismatch detected after IPI");
							Debug.WriteLineM1("E", "smp", "probe.tlb_replacement_mismatch");
						}
					}
					if (delayIpi)
					{
						if (Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0) != 1)
						{
							Debug.WriteLineM1("E", "smp", "probe.delayed_ipi_target_left_wait");
							Debug.Fatal();
						}
						Debug.WriteLine("x64.AP: delayed IPI target remains in managed wait");
						Debug.WriteLineM1("I", "smp", "probe.delayed_ipi_target_waiting");
					}
					Debug.WriteLine("x64.AP: IPI exchange failed for APIC ID: ", (ulong)id);
					Debug.WriteLineM1("E", "smp", "probe.ipi_exchange_failed", "apic_id", (ulong)id);
					Debug.Fatal();
				}
				for (var attempt = 0u; attempt < PollLimit && status == 1; attempt++)
				{
					status = Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0);
					if (injectCleanupFailure && ApIpiProbe.CleanupFailureObserved())
					{
						Debug.WriteLine("x64.AP: IPI cleanup failure retained target and mapping");
						Debug.WriteLineM1("E", "smp", "probe.ipi_cleanup_failed");
						Debug.Fatal();
					}
					Native.Pause();
				}
				var managedId = Native.CmpXChgLoad32(ref managedProbeId, 0, 0);
				if (status != 2)
				{
					// A late AP could still use the audited mapping, so keep its lock on fatal timeout.
					Debug.WriteLineM1("E", "smp", "probe.managed_return_timeout", "apic_id", (ulong)id);
					Debug.Fatal();
				}
				if (managedIpiProbe && !ApIpiProbe.Complete())
				{
					Debug.WriteLineM1("E", "smp", "probe.ipi_completion_failed", "apic_id", (ulong)id);
					Debug.Fatal();
				}
				if (managedIpiProbe)
					Debug.WriteLine("ipi.roundtrip apic_id=" + id + " slot=" + LimineProcessorValidator.GetSlot(processorSlots, id) +
						" sent=" + ApIpiProbe.SentCount + " received=" + ApIpiProbe.ReceivedCount);

				if (managedApicRegisterProbe && !PageTable.FinishSecondaryApicProbe(managedMtrrAddress, managedMtrrPat,
					managedMtrrType, managedApicMapping, mappingState))
				{
					Debug.WriteLineM1("E", "smp", "probe.apic_mapping_changed");
					Debug.Fatal();
				}
				if (managedId != (int)id + 1)
				{
					Debug.WriteLine("x64.AP: managed probe failed for APIC ID: ", (ulong)id);
					Debug.WriteLineM1("E", "smp", "probe.managed_failed", "apic_id", (ulong)id);
					Debug.Fatal();
				}
				if (managedApicRegisterProbe)
				{
					Debug.WriteLine("x64.AP: APIC routing snapshot for ID: ", (ulong)id);
					Debug.WriteLineHex("x64.AP: SVR: ", managedApicRouting[0]);
					Debug.WriteLineHex("x64.AP: TPR: ", managedApicRouting[1]);
					Debug.WriteLineHex("x64.AP: PPR: ", managedApicRouting[2]);
					Debug.WriteLineHex("x64.AP: ICR: ", managedApicRouting[3]);
					Debug.WriteLineHex("x64.AP: LVT timer: ", managedApicRouting[4]);
					Debug.WriteLineHex("x64.AP: LINT0: ", managedApicRouting[5]);
					Debug.WriteLineHex("x64.AP: LINT1: ", managedApicRouting[6]);
					Debug.WriteLineM1("D", "smp", "probe.apic_routing.svr", "apic_id", (ulong)id, "value", managedApicRouting[0]);
					Debug.WriteLineM1("D", "smp", "probe.apic_routing.tpr", "apic_id", (ulong)id, "value", managedApicRouting[1]);
					Debug.WriteLineM1("D", "smp", "probe.apic_routing.ppr", "apic_id", (ulong)id, "value", managedApicRouting[2]);
					Debug.WriteLineM1("D", "smp", "probe.apic_routing.icr", "apic_id", (ulong)id, "value", managedApicRouting[3]);
					Debug.WriteLineM1("D", "smp", "probe.apic_routing.lvt_timer", "apic_id", (ulong)id, "value", managedApicRouting[4]);
					Debug.WriteLineM1("D", "smp", "probe.apic_routing.lint0", "apic_id", (ulong)id, "value", managedApicRouting[5]);
					Debug.WriteLineM1("D", "smp", "probe.apic_routing.lint1", "apic_id", (ulong)id, "value", managedApicRouting[6]);
				}
				if (testTlb)
				{
					Debug.WriteLine("x64.AP: TLB remap and IPI invalidation verified for ID: ", (ulong)id);
					Debug.WriteLineM1("I", "smp", "probe.tlb_remap_verified", "apic_id", (ulong)id);
				}
				if (testTimer)
				{
					Debug.WriteLine("x64.AP: one-shot timer verified for ID: ", (ulong)id);
					Debug.WriteLineM1("I", "smp", "probe.one_shot_timer_verified", "apic_id", (ulong)id);
				}
				ManagedProbeCount++;
			}
			if (testException)
			{
				Debug.WriteLine("x64.AP: quarantine acknowledged before exception: ", (ulong)id);
				Debug.WriteLineM1("I", "smp", "quarantine.acknowledged_before_exception", "apic_id", (ulong)id);
				Native.CmpXChgLoad32((handoff + 28).ToInt64(), 1, 0);
				for (var attempt = 0u; attempt < PollLimit && status == 1; attempt++)
				{
					status = Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0);
					Native.Pause();
				}
				if (status == 1)
				{
					Debug.WriteLineM1("E", "smp", "probe.quarantine_exception_timeout");
					Debug.Fatal();
				}
			}
		}
		if (managedParallelProbe)
			FinishParallelProbe(cpus, handoffs, count, bspId);
		CheckQuarantined(cpus, handoffs, count, bspId);
		Debug.WriteLineM1("I", "smp", "quarantine.processors_acknowledged", "count", (ulong)QuarantinedCount);
	}

	private static void FinishParallelProbe(Pointer cpus, Pointer handoffs, ulong count, uint bspId)
	{
		Interlocked.Exchange(ref parallelGate, 1);
		if (!EnterParallelPhase() || !VerifyParallelVisibility(0))
		{
			Debug.WriteLineM1("E", "smp", "probe.parallel_visibility_failed");
			Debug.Fatal();
		}
		for (var iteration = 0; iteration < ParallelIterations; iteration++)
			Interlocked.Increment(ref parallelCounter);

		for (var index = 0u; index < count; index++)
		{
			var info = new Pointer(cpus.Load64(index * 8));
			var id = info.Load32(4);
			if (id == bspId)
				continue;
			var handoff = handoffs + index * HandoffSize;
			var status = 1;
			for (var attempt = 0u; attempt < PollLimit && status == 1; attempt++)
			{
				status = Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0);
				Native.Pause();
			}
			if (status != 2 || Interlocked.CompareExchange(ref parallelCompleted[id], 0, 0) != 1)
			{
				Debug.WriteLineM1("E", "smp", "probe.parallel_completion_failed", "apic_id", (ulong)id);
				Debug.Fatal();
			}
			ParallelProbeCount++;
			ManagedProbeCount++;
		}
		if (Interlocked.CompareExchange(ref parallelFailure, 0, 0) != 0 ||
			Interlocked.CompareExchange(ref parallelCounter, 0, 0) != (int)count * ParallelIterations)
		{
			Debug.WriteLineM1("E", "smp", "probe.parallel_atomic_mismatch");
			Debug.Fatal();
		}
		for (var slot = 0; slot < parallelSlotClaims.Length; slot++)
		{
			if (Interlocked.CompareExchange(ref parallelSlotClaims[slot], 0, 0) != 1)
			{
				Debug.WriteLineM1("E", "smp", "probe.parallel_slot_unclaimed");
				Debug.Fatal();
			}
		}
		Debug.WriteLine("x64.AP: parallel all-core visibility verified");
		Debug.WriteLineM1("I", "smp", "probe.parallel_visibility_verified");
	}

	[NoSafePoint]
	private static void ParallelManagedProbe()
	{
		var id = (uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF;
		if (id >= 255)
		{
			Interlocked.Exchange(ref parallelFailure, 1);
			return;
		}
		if (parallelInjectFailure)
		{
			Interlocked.Exchange(ref parallelFailure, 1);
			Interlocked.Exchange(ref parallelReady[id], 1);
			return;
		}
		var slot = LimineProcessorValidator.GetSlot(processorSlots, id);
		if (slot <= 0 || slot >= parallelParticipants || Interlocked.CompareExchange(ref parallelSlotClaims[slot], 1, 0) != 0)
		{
			Interlocked.Exchange(ref parallelFailure, 1);
			return;
		}
		if (Interlocked.CompareExchange(ref parallelReady[id], 1, 0) != 0)
		{
			Interlocked.Exchange(ref parallelFailure, 1);
			return;
		}
		var released = false;
		for (var attempt = 0u; attempt < PollLimit * 20 && !released; attempt++)
		{
			released = Interlocked.CompareExchange(ref parallelGate, 0, 0) != 0;
			Native.Pause();
		}
		if (!released)
		{
			Interlocked.Exchange(ref parallelFailure, 1);
			return;
		}
		if (!EnterParallelPhase())
			return;
		if (managedInterruptProbe && !TryManagedInterruptProbe(parallelContainmentIdtrs[id]))
		{
			Interlocked.Exchange(ref parallelFailure, 1);
			return;
		}
		if (!VerifyParallelVisibility(slot))
			return;
		for (var iteration = 0; iteration < ParallelIterations; iteration++)
			Interlocked.Increment(ref parallelCounter);
		Interlocked.Exchange(ref parallelCompleted[id], 1);
	}

	[NoSafePoint]
	private static bool EnterParallelPhase()
	{
		Interlocked.Increment(ref parallelEntered);
		for (var attempt = 0u; attempt < PollLimit * 20; attempt++)
		{
			if (Interlocked.CompareExchange(ref parallelEntered, 0, 0) == parallelParticipants)
				return true;
			if (Interlocked.CompareExchange(ref parallelFailure, 0, 0) != 0)
				return false;
			Native.Pause();
		}
		Interlocked.Exchange(ref parallelFailure, 1);
		return false;
	}

	[NoSafePoint]
	private static bool VerifyParallelVisibility(int slot)
	{
		Interlocked.Exchange(ref parallelPublishedValues[slot], 0x41000000 + slot);
		Interlocked.Increment(ref parallelPublished);
		for (var attempt = 0u; attempt < PollLimit * 20; attempt++)
		{
			if (Interlocked.CompareExchange(ref parallelFailure, 0, 0) != 0)
				return false;
			if (Interlocked.CompareExchange(ref parallelPublished, 0, 0) == parallelParticipants)
			{
				for (var index = 0; index < parallelParticipants; index++)
				{
					if (Interlocked.CompareExchange(ref parallelPublishedValues[index], 0, 0) != 0x41000000 + index)
					{
						Interlocked.Exchange(ref parallelFailure, 1);
						return false;
					}
				}
				return true;
			}
			Native.Pause();
		}
		Interlocked.Exchange(ref parallelFailure, 1);
		return false;
	}

	[NoSafePoint]
	private static void ManagedProbe()
	{
		var id = (int)((Native.CpuIdRBX(1, 0) >> 24) & 0xFF);
		if (managedMtrrProbe && !LocalAPIC.MatchesSecondaryMtrr(managedMtrrAddress, managedMtrrPat, managedMtrrType))
		{
			Native.CmpXChgLoad32(ref managedProbeId, -1, 0);
			return;
		}
		if (managedApicRegisterProbe && !LocalAPIC.TestSecondaryRegisters(managedApicMapping, managedApicRoot,
			managedApicPagingMode, managedMtrrAddress, managedMtrrPat, managedMtrrType,
			(uint)(managedApicRegisterInjectFailure ? id ^ 1 : id), managedApicRouting))
		{
			Native.CmpXChgLoad32(ref managedProbeId, -1, 0);
			return;
		}
		if (managedInterruptProbe && !TryManagedInterruptProbe(managedContainmentIdtr))
		{
			Native.CmpXChgLoad32(ref managedProbeId, -1, 0);
			return;
		}
		if (managedIpiProbe && (!ApIpiProbe.RunTarget(managedContainmentIdtr) ||
			!LocalAPIC.TestSecondaryRegisters(managedApicMapping, managedApicRoot, managedApicPagingMode,
				managedMtrrAddress, managedMtrrPat, managedMtrrType, (uint)id, managedApicRouting)))
		{
			Native.CmpXChgLoad32(ref managedProbeId, -1, 0);
			return;
		}
		if (managedProbeInjectFailure)
			id ^= 1;
		Native.CmpXChgLoad32(ref managedProbeId, id + 1, 0);
	}

	[NoSafePoint]
	private static bool TryManagedInterruptProbe(ulong containmentIdtr)
	{
		const ulong requiredFeatures = (1UL << 24) | (1UL << 25) | (1UL << 26);
		if ((Native.CpuIdRDX(1, 0) & requiredFeatures) != requiredFeatures || containmentIdtr == 0)
			return false;
		SSE.Setup();
		if (!IDT.SetupProcessor())
			return false;
		Native.Int(255);
		Native.Lidt(containmentIdtr);
		return true;
	}

	private static void CheckQuarantined(Pointer cpus, Pointer handoffs, ulong count, uint bspId)
	{
		for (var index = 0u; index < count; index++)
		{
			var info = new Pointer(cpus.Load64(index * 8));
			var id = info.Load32(4);
			if (id == bspId)
				continue;
			var handoff = handoffs + index * HandoffSize;
			var expectedStatus = handoff.Load64(48) == 0 || (managedParallelProbe && Interlocked.CompareExchange(ref parallelGate, 0, 0) == 0) ? 1 : 2;
			if (Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0) != expectedStatus)
			{
				Debug.WriteLine("x64.AP: quarantined processor failed for APIC ID: ", (ulong)id);
				Debug.WriteLineM1("E", "smp", "quarantine.processor_failed", "apic_id", (ulong)id);
				Debug.Fatal();
			}
		}
	}
}
