// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.InteropServices;
using System.Threading;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

internal static class ApStartup
{
	private const uint HandoffSize = 64;
	private const uint StackSize = 16384;
	private const uint PollLimit = 20000000;
	private static int[] startupSlots;
	private static int[] slots;
	private static uint[] apicIdsBySlot;
	private static int[] ready;
	private static int release;
	private static bool injectStartupTimeout;
	private static bool injectHandoffFailure;
	private static bool injectLateReady;
	private static bool injectBeforeRegistration;
	private static bool injectAfterRegistration;
	private static bool injectMappingLockStall;
	private static int timeoutProbeEntered;
	private static int rejectionProbeObserved;
	private static int lateProbeRelease;
	private static int lateProbeRejected;
	private static int registrationProbeRejected;
	private static Pointer apicMapping;
	private static ulong apicPhysical;
	private static ulong pat;
	private static byte memoryType;
	private static ulong root;
	private static ulong pagingMode;
	private static uint[] timerCounts;
	private static ProcessorTopologyInfo[] topologyByStartupSlot;
	private static Pointer bootstrapStack;

	internal static Pointer ApicMapping => apicMapping;

	internal static int ProcessorCount { get; private set; } = 1;
	internal static bool IsEnabled { get; private set; }
	internal static bool StartupCompleted { get; private set; }

	internal static void SetBootstrapStack(Pointer stack) => bootstrapStack = stack;

	[NoSafePoint]
	internal static bool TryGetApicId(int processorSlot, out uint apicId)
	{
		apicId = 0;
		if (apicIdsBySlot == null || processorSlot < 0 || processorSlot >= ProcessorCount)
			return false;
		apicId = apicIdsBySlot[processorSlot];
		return true;
	}

	internal static void InitializeBootstrapTopology(uint bootstrapApicId)
	{
		ProcessorCount = 1;
		IsEnabled = false;
		StartupCompleted = false;
		ProcessorInformation.InitializeTopology(1);
		ProcessorInformation.SetTopology(ProcessorTopologyDiscovery.CaptureCurrentProcessor(0, bootstrapApicId));
	}

	private static class NativeMethods
	{
		[DllImport("Mosa.Compiler.x64.Intrinsic::GetLimineApTrampoline")]
		internal static extern Pointer GetApTrampoline();
	}

	internal static void Start(Pointer cpus, ulong count, uint bspId, int[] processorSlots)
	{
		if (count < 2 || count > 255 || processorSlots == null)
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.inventory_invalid");
			Debug.Fatal();
		}
		if (!LocalAPIC.TryInspectBootstrap(out apicPhysical, out pat) || !LocalAPIC.TryInspectMtrr(out memoryType))
		{
			SkipManagedProcessors("x64_scheduler.apic_unavailable");
			return;
		}
		var injectPreflightFailure = BootOptions.IsValue("x64-ap-preflight-failure-test", "1");
		if (!PageTable.TryBeginSmpApic(apicPhysical, pat, memoryType, out apicMapping, out var state, out root, out pagingMode))
		{
			SkipManagedProcessors("x64_scheduler.apic_mapping_unavailable");
			return;
		}
		var apicAndTimerAvailable = false;
		try
		{
			apicAndTimerAvailable = (apicMapping.Load32(0x20) >> 24) == bspId && (apicMapping.Load32(0xF0) & 0x100) != 0 &&
				FirmwarePerformanceTimer.IsAvailable && !injectPreflightFailure;
		}
		finally
		{
			if (!PageTable.FinishSecondaryApicProbe(apicPhysical, pat, memoryType, apicMapping, state))
			{
				Debug.WriteLineM1("E", "smp", "x64_scheduler.apic_mapping_changed");
				Debug.Fatal();
			}
		}
		if (!apicAndTimerAvailable)
		{
			SkipManagedProcessors("x64_scheduler.apic_or_timer_unavailable");
			return;
		}

		var ids = new int[(int)count];
		startupSlots = processorSlots;
		slots = new int[processorSlots.Length];
		for (var index = 0; index < processorSlots.Length; index++)
			slots[index] = processorSlots[index];
		injectStartupTimeout = BootOptions.IsValue("x64-ap-startup-timeout-test", "1");
		injectHandoffFailure = BootOptions.IsValue("x64-ap-handoff-failure-test", "1");
		injectLateReady = BootOptions.IsValue("x64-ap-late-ready-test", "1");
		injectBeforeRegistration = BootOptions.IsValue("x64-ap-before-registration-test", "1");
		injectAfterRegistration = BootOptions.IsValue("x64-ap-after-registration-test", "1");
		injectMappingLockStall = BootOptions.IsValue("x64-ap-mapping-lock-stall-test", "1");
		apicIdsBySlot = new uint[(int)count];
		topologyByStartupSlot = new ProcessorTopologyInfo[(int)count];
		for (var index = 0u; index < count; index++)
		{
			var id = new Pointer(cpus.Load64(index * 8)).Load32(4);
			var slot = LimineProcessorValidator.GetSlot(slots, id);
			if (slot < 0 || slot >= ids.Length)
				Debug.Fatal();
			ids[slot] = (int)id;
			apicIdsBySlot[slot] = id;
			topologyByStartupSlot[slot] = ProcessorTopologyInfo.CreateUnknown(slot, id);
		}
		topologyByStartupSlot[0] = ProcessorTopologyDiscovery.CaptureCurrentProcessor(0, bspId);
		ready = new int[(int)count];
		timerCounts = new uint[(int)count];

		var trampoline = NativeMethods.GetApTrampoline();
		var trampolinePhysical = Pointer.Zero;
		if (BootOptions.IsValue("x64-ap-trampoline-failure-test", "1") || trampoline.IsNull ||
			(trampoline.ToUInt64() & 0xFFF) > Page.Size - 160 ||
			!PageTable.TryGetPhysicalAddressFromVirtual(trampoline, out trampolinePhysical) ||
			!PageTable.IsExecutableAddress(trampoline) || !PageTable.IsExecutableAddress(trampoline + 159))
		{
			SkipManagedProcessors("x64_scheduler.trampoline_unavailable");
			return;
		}
		var idt = BootPageAllocator.AllocatePage();
		var handoffs = BootPageAllocator.AllocatePages((uint)((count * HandoffSize + Page.Size - 1) / Page.Size));
		var allocation = BootPageAllocator.AllocatePages((uint)count * (StackSize / Page.Size) + StackSize / Page.Size - 1);
		var stacks = new Pointer((allocation.ToUInt64() + StackSize - 1) & ~((ulong)StackSize - 1));
		var entry = Intrinsic.GetDelegateMethodAddress(new Action(EnterManagedMode));
		if (entry.IsNull || !PageTable.IsExecutableAddress(entry) || !PageTable.IsWritableRange(idt, Page.Size) ||
			!PageTable.IsWritableRange(handoffs, (uint)count * HandoffSize) || !PageTable.IsWritableRange(stacks, (uint)count * StackSize))
		{
			SkipManagedProcessors("x64_scheduler.resources_unavailable");
			return;
		}
		var exception = trampoline.ToUInt64() + 128;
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
		if (!X64ProcessorTables.Initialize((int)count) ||
			!X64ProcessorTables.Prepare(0, bspId, bootstrapStack))
		{
			SkipManagedProcessors("x64_scheduler.processor_tables_unavailable");
			return;
		}
		for (var index = 0u; index < count; index++)
		{
			var id = new Pointer(cpus.Load64(index * 8)).Load32(4);
			if (id == bspId)
				continue;
			var slot = LimineProcessorValidator.GetSlot(slots, id);
			var stackTop = stacks + index * StackSize + StackSize;
			if (!X64ProcessorTables.Prepare(slot, id, stackTop))
			{
				Interlocked.Exchange(ref ready[slot], -1);
				slots[id] = -1;
				Debug.WriteLineM1("W", "smp", "x64_scheduler.processor_start_failed", "apic_id", (ulong)id);
			}
		}
		if (!X64ProcessorTables.InstallDescriptorTables(0) || !X64ProcessorTables.ActivateInterrupts(0) ||
			!LocalAPIC.ActivateSpuriousInterrupt(apicMapping))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.processor_tables_install_failed");
			Debug.Fatal();
		}
		LimineSecondaryProcessors.ProtectStartupResources(trampolinePhysical.ToUInt64() & ~0xFFFUL, stacks);
		for (var index = 0u; index < count; index++)
		{
			var info = new Pointer(cpus.Load64(index * 8));
			var id = info.Load32(4);
			if (id == bspId)
				continue;
			var slot = LimineProcessorValidator.GetSlot(startupSlots, id);
			if (Interlocked.CompareExchange(ref ready[slot], 0, 0) < 0)
				continue;
			var handoff = handoffs + index * HandoffSize;
			var stack = stacks + index * StackSize;
			stack.Store64(0, handoff.ToUInt64());
			handoff.Store16(0, 4095);
			handoff.Store64(2, idt.ToUInt64());
			handoff.Store32(16, 0);
			handoff.Store32(20, id);
			handoff.Store32(24, 0);
			handoff.Store32(28, 0);
			handoff.Store64(32, (stack + StackSize).ToUInt64());
			handoff.Store64(40, 0UL);
			handoff.Store64(48, entry.ToUInt64());
			info.Store64(24, handoff.ToUInt64());
			if (Native.CmpXChgLoad64((info + 16).ToInt64(), trampoline.ToInt64(), 0) != 0)
				Debug.Fatal();
			if ((injectStartupTimeout || injectLateReady) && slot == 1)
			{
				for (var attempt = 0u; attempt < PollLimit && Interlocked.CompareExchange(ref timeoutProbeEntered, 0, 0) == 0; attempt++)
					Native.Pause();
				if (Interlocked.CompareExchange(ref timeoutProbeEntered, 0, 0) != 0)
					Debug.WriteLineM1("I", "smp", "x64_scheduler.timeout_probe_entered", "apic_id", (ulong)id);
			}
			var status = 0;
			var limit = (injectStartupTimeout || injectLateReady) && slot == 1 ? 100000u : PollLimit;
			for (var attempt = 0u; attempt < limit && status == 0; attempt++)
			{
				status = Interlocked.CompareExchange(ref ready[slot], 0, 0);
				if (status == 0)
					Native.Pause();
			}
			if (status != 1 || Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0) != 1 ||
				handoff.Load64(40) != (stack + StackSize).ToUInt64() || (injectHandoffFailure && slot == 1))
			{
				Interlocked.Exchange(ref ready[slot], -1);
				slots[id] = -1;
				Debug.WriteLineM1("W", "smp", "x64_scheduler.processor_start_failed", "apic_id", (ulong)id);
				if (injectHandoffFailure && slot == 1 && status == 1)
				{
					for (var attempt = 0u; attempt < PollLimit && Interlocked.CompareExchange(ref rejectionProbeObserved, 0, 0) == 0; attempt++)
						Native.Pause();
					if (Interlocked.CompareExchange(ref rejectionProbeObserved, 0, 0) != 0)
						Debug.WriteLineM1("I", "smp", "x64_scheduler.rejection_observed", "apic_id", (ulong)id);
				}
			}
		}

		var activeCount = 1;
		var activeTopology = new ProcessorTopologyInfo[(int)count];
		activeTopology[0] = topologyByStartupSlot[0];
		ids[0] = (int)bspId;
		for (var index = 0u; index < count; index++)
		{
			var id = new Pointer(cpus.Load64(index * 8)).Load32(4);
			if (id == bspId)
				continue;
			var startupSlot = LimineProcessorValidator.GetSlot(processorSlots, id);
			if (startupSlot > 0 && Interlocked.CompareExchange(ref ready[startupSlot], 0, 0) == 1)
			{
				var topology = topologyByStartupSlot[startupSlot];
				activeTopology[activeCount] = new ProcessorTopologyInfo(activeCount, topology.ApicId, topology.PackageId,
					topology.CoreId, topology.SiblingGroup, topology.SiblingIndex, topology.PlacementRank, topology.CoreType,
					topology.L1DataCacheBytes, topology.L1InstructionCacheBytes, topology.L2CacheBytes);
				ids[activeCount] = (int)id;
				apicIdsBySlot[activeCount] = id;
				slots[id] = activeCount;
				X64ProcessorTables.SetSlot(startupSlot, activeCount);
				activeCount++;
			}
			else
				slots[id] = -1;
		}
		ProcessorInformation.InitializeTopology(activeCount);
		for (var slot = 0; slot < activeCount; slot++)
			ProcessorInformation.SetTopology(activeTopology[slot]);

		if (BootOptions.IsValue("x64-topology-test", "1"))
		{
			for (var slot = 0; slot < activeCount; slot++)
			{
				var id = (uint)ids[slot];
				var startupSlot = LimineProcessorValidator.GetSlot(processorSlots, id);
				if (!X64ProcessorTables.TryGetPreparedState(startupSlot, out var stack, out var gdt, out var idtTable, out var taskState, out var perCpu))
					Debug.Fatal();

				Debug.WriteLine("topology.prepared slot=" + slot + " startup_slot=" + startupSlot + " apic_id=" + id +
					" stack=" + stack.ToUInt64() + " gdt=" + gdt.ToUInt64() + " idt=" + idtTable.ToUInt64() +
					" tss=" + taskState.ToUInt64() + " per_cpu=" + perCpu.ToUInt64());
			}
		}

		ProcessorCount = activeCount;
		IsEnabled = activeCount > 1;
		WakeupIpi.Initialize(activeCount);
		if (activeCount > 1)
		{
			var activeIds = new int[activeCount];
			for (var slot = 0; slot < activeCount; slot++)
				activeIds[slot] = ids[slot];
			TlbShootdown.Initialize(activeIds, apicMapping, apicPhysical, pat, memoryType);
		}
		if (injectLateReady)
		{
			Interlocked.Exchange(ref lateProbeRelease, 1);
			for (var attempt = 0u; attempt < PollLimit && Interlocked.CompareExchange(ref lateProbeRejected, 0, 0) == 0; attempt++)
				Native.Pause();
			if (Interlocked.CompareExchange(ref lateProbeRejected, 0, 0) != 0)
				Debug.WriteLineM1("I", "smp", "x64_scheduler.late_ready_rejected");
		}
		StartupCompleted = true;
		Debug.WriteLineM1("I", "smp", "x64_scheduler.processors_parked", "count", (ulong)(activeCount - 1));
	}

	private static void SkipManagedProcessors(string reason)
	{
		Debug.WriteLineM1("W", "smp", reason);
		StartupCompleted = true;
	}

	[NoSafePoint]
	internal static int GetProcessorIndex()
	{
		if (!IsEnabled)
			return 0;
		var id = apicMapping.Load32(0x20) >> 24;
		return LimineProcessorValidator.GetSlot(slots, id);
	}

	[NoSafePoint]
	internal static void SendEndOfInterrupt() => LocalAPIC.SendEndOfInterrupt(apicMapping);

	internal static void EnableManagedProcessors()
	{
		if (!IsEnabled)
			return;
		Interlocked.Exchange(ref release, 1);
		if (!WaitForManagedProcessors(ProcessorCount))
		{
			var revoked = 0;
			for (var slot = 1; slot < ProcessorCount; slot++)
			{
				if (!BareMetal.Scheduler.IsProcessorPending(slot))
					continue;
				var owner = PageTable.MappingLockOwner;
				var ownerSlot = PageTable.MappingLockOwnerSlot(owner);
				if (owner != 0 && (ownerSlot < 0 || ownerSlot >= ProcessorCount || ownerSlot == slot ||
					PageTable.MappingLockOwnerApicId(owner) != (int)apicIdsBySlot[ownerSlot]))
				{
					PageTable.ReportMappingLockTimeout(owner);
					Debug.Fatal();
				}
				if (!BareMetal.Scheduler.RevokeProcessorSlot(slot))
					continue;
				TlbShootdown.RevokeProcessor(slot);
				revoked++;
				Debug.WriteLineM1("W", "smp", "x64_scheduler.processor_revoked", "slot", (ulong)slot, "apic_id", apicIdsBySlot[slot]);
			}
			if ((injectBeforeRegistration || injectAfterRegistration) && revoked != 0)
			{
				for (var attempt = 0u; attempt < PollLimit && Interlocked.CompareExchange(ref registrationProbeRejected, 0, 0) == 0; attempt++)
					Native.Pause();
				if (Interlocked.CompareExchange(ref registrationProbeRejected, 0, 0) == 0)
				{
					Debug.WriteLineM1("E", "smp", "x64_scheduler.rejection_probe_timeout");
					Debug.Fatal();
				}
				Debug.WriteLineM1("I", "smp", injectBeforeRegistration ? "x64_scheduler.before_registration_rejected" : "x64_scheduler.after_registration_rejected");
			}
			if (!WaitForManagedProcessors(ProcessorCount - revoked))
			{
				Debug.WriteLineM1("E", "smp", "x64_scheduler.start_timeout");
				var owner = PageTable.MappingLockOwner;
				if (owner != 0)
					PageTable.ReportMappingLockTimeout(owner);
				Debug.Fatal();
			}
		}
		Debug.WriteLineM1("I", "smp", "x64_scheduler.enabled");
	}

	private static bool WaitForManagedProcessors(int expected)
	{
		for (var attempt = 0u; attempt < PollLimit; attempt++)
		{
			if (BareMetal.Scheduler.StartedProcessorCount == expected)
				return true;
			Native.Pause();
		}
		return BareMetal.Scheduler.StartedProcessorCount == expected;
	}

	[NoSafePoint]
	private static void EnterManagedMode()
	{
		var id = (uint)((Native.CpuIdRBX(1, 0) >> 24) & 0xFF);
		var startupSlot = LimineProcessorValidator.GetSlot(startupSlots, id);
		if (startupSlot <= 0 || startupSlot >= ready.Length ||
			Interlocked.CompareExchange(ref ready[startupSlot], 0, 0) < 0)
			ParkRejectedProcessor();
		if (injectStartupTimeout && startupSlot == 1)
		{
			Interlocked.Exchange(ref timeoutProbeEntered, 1);
			while (Interlocked.CompareExchange(ref ready[startupSlot], 0, 0) == 0)
				Native.Pause();
			ParkRejectedProcessor();
		}
		const ulong requiredFeatures = (1UL << 24) | (1UL << 25) | (1UL << 26);
		if ((Native.GetCR3() & 0x000FFFFFFFFFF000UL) != root ||
			(Native.GetCR4() & (1UL << 12)) != pagingMode || (Native.CpuIdRDX(1, 0) & requiredFeatures) != requiredFeatures ||
			!LocalAPIC.MatchesSecondaryMtrr(apicPhysical, pat, memoryType))
			FailAndPark(startupSlot, "x64_scheduler.processor_invalid", id);

		SSE.Setup();
		if (!X64ProcessorTables.InstallDescriptorTables(startupSlot) || !X64ProcessorTables.ActivateInterrupts(startupSlot))
			FailAndPark(startupSlot, "x64_scheduler.processor_tables_install_failed", id);

		Native.Invlpg(apicMapping.ToUInt64());
		if ((apicMapping.Load32(0x20) >> 24) != id || !LocalAPIC.IsSecondaryProcessorQuiescent(apicMapping) ||
			!LocalAPIC.TryCalibrateSchedulerTimer(apicMapping, InterruptVector.SchedulerTimer, out timerCounts[startupSlot]) ||
			!LocalAPIC.StartSchedulerTimer(apicMapping, timerCounts[startupSlot]))
			FailAndPark(startupSlot, "x64_scheduler.apic_or_calibration_failed", id);

		if (injectLateReady && startupSlot == 1)
		{
			Interlocked.Exchange(ref timeoutProbeEntered, 1);
			while (Interlocked.CompareExchange(ref lateProbeRelease, 0, 0) == 0)
				Native.Pause();
		}
		topologyByStartupSlot[startupSlot] = ProcessorTopologyDiscovery.CaptureCurrentProcessor(startupSlot, id);
		if (Interlocked.CompareExchange(ref ready[startupSlot], 1, 0) != 0)
		{
			if (injectLateReady && startupSlot == 1)
				Interlocked.Exchange(ref lateProbeRejected, 1);
			ParkRejectedProcessor();
		}
		while (Interlocked.CompareExchange(ref release, 0, 0) == 0)
		{
			if (Interlocked.CompareExchange(ref ready[startupSlot], 0, 0) < 0)
			{
				if (injectHandoffFailure && startupSlot == 1)
					Interlocked.Exchange(ref rejectionProbeObserved, 1);
				ParkRejectedProcessor();
			}
			Native.Pause();
		}

		var slot = LimineProcessorValidator.GetSlot(slots, id);
		if (slot <= 0 || slot >= ProcessorCount)
			ParkRejectedProcessor();
		Native.Cli();
		if (slot == 1 && injectMappingLockStall)
		{
			PageTable.LockMappings();
			Debug.WriteLineM1("I", "smp", "x64_scheduler.lock_probe_entered");
			while (true)
				Native.Pause();
		}
		if (slot == 1 && injectBeforeRegistration)
		{
			while (!TlbShootdown.IsProcessorRevoked(slot))
				Native.Pause();
		}
		if (!TlbShootdown.RegisterProcessor())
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
		Debug.Fatal();
	}

	[NoSafePoint]
	private static void FailAndPark(int slot, string message, uint apicId)
	{
		Debug.WriteLineM1("W", "smp", message, "apic_id", (ulong)apicId);
		Interlocked.CompareExchange(ref ready[slot], -1, 0);
		ParkRejectedProcessor();
	}

	[NoSafePoint]
	private static void ParkRejectedProcessor()
	{
		Native.Cli();
		while (true)
			Native.Hlt();
	}
}
