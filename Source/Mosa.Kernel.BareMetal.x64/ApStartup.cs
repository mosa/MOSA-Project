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
	private static int[] slots;
	private static uint[] apicIdsBySlot;
	private static int[] ready;
	private static int release;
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
		ProcessorInformation.InitializeTopology(1);
		ProcessorInformation.SetTopology(X64ProcessorTopology.ReadCurrentProcessor(0, bootstrapApicId));
	}

	[DllImport("Mosa.Compiler.x64.Intrinsic::GetLimineApTrampoline")]
	private static extern Pointer GetApTrampoline();

	internal static void Start(Pointer cpus, ulong count, uint bspId, int[] processorSlots)
	{
		if (count < 2 || count > 255 || processorSlots == null || !LocalAPIC.TryInspectBootstrap(out apicPhysical, out pat) ||
			!LocalAPIC.TryInspectMtrr(out memoryType))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.apic_or_inventory_invalid");
			Debug.Fatal();
		}
		if (!PageTable.TryBeginSmpApic(apicPhysical, pat, memoryType, out apicMapping, out var state, out root, out pagingMode))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.apic_mapping_unavailable");
			Debug.Fatal();
		}
		try
		{
			if ((apicMapping.Load32(0x20) >> 24) != bspId || (apicMapping.Load32(0xF0) & 0x100) == 0 ||
				!FirmwarePerformanceTimer.IsAvailable)
			{
				Debug.WriteLineM1("E", "smp", "x64_scheduler.apic_or_timer_unavailable");
				Debug.Fatal();
			}
		}
		finally
		{
			if (!PageTable.FinishSecondaryApicProbe(apicPhysical, pat, memoryType, apicMapping, state))
			{
				Debug.WriteLineM1("E", "smp", "x64_scheduler.apic_mapping_changed");
				Debug.Fatal();
			}
		}

		var ids = new int[(int)count];
		slots = processorSlots;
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
		topologyByStartupSlot[0] = X64ProcessorTopology.ReadCurrentProcessor(0, bspId);
		ready = new int[(int)count];
		timerCounts = new uint[(int)count];

		var trampoline = GetApTrampoline();
		if (trampoline.IsNull || (trampoline.ToUInt64() & 0xFFF) > Page.Size - 160 ||
			!PageTable.TryGetPhysicalAddressFromVirtual(trampoline, out var trampolinePhysical) ||
			!PageTable.IsExecutableAddress(trampoline) || !PageTable.IsExecutableAddress(trampoline + 159))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.trampoline_unavailable");
			Debug.Fatal();
		}
		var idt = BootPageAllocator.AllocatePage();
		var handoffs = BootPageAllocator.AllocatePages((uint)((count * HandoffSize + Page.Size - 1) / Page.Size));
		var allocation = BootPageAllocator.AllocatePages((uint)count * (StackSize / Page.Size) + StackSize / Page.Size - 1);
		var stacks = new Pointer((allocation.ToUInt64() + StackSize - 1) & ~((ulong)StackSize - 1));
		var entry = Intrinsic.GetDelegateMethodAddress(new Action(EnterManagedMode));
		if (entry.IsNull || !PageTable.IsExecutableAddress(entry) || !PageTable.IsWritableRange(idt, Page.Size) ||
			!PageTable.IsWritableRange(handoffs, (uint)count * HandoffSize) || !PageTable.IsWritableRange(stacks, (uint)count * StackSize))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.resources_unavailable");
			Debug.Fatal();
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
			Debug.WriteLineM1("E", "smp", "x64_scheduler.processor_tables_unavailable");
			Debug.Fatal();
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
			var slot = LimineProcessorValidator.GetSlot(slots, id);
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
			var status = 0;
			for (var attempt = 0u; attempt < PollLimit && status == 0; attempt++)
			{
				status = Interlocked.CompareExchange(ref ready[slot], 0, 0);
				if (status == 0)
					Native.Pause();
			}
			if (status != 1 || Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0) != 1 ||
				handoff.Load64(40) != (stack + StackSize).ToUInt64())
			{
				Interlocked.CompareExchange(ref ready[slot], -1, 0);
				slots[id] = -1;
				Debug.WriteLineM1("W", "smp", "x64_scheduler.processor_start_failed", "apic_id", (ulong)id);
			}
		}

		var activeCount = 1;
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
				topologyByStartupSlot[activeCount] = new ProcessorTopologyInfo(activeCount, topology.ApicId, topology.PackageId,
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
			ProcessorInformation.SetTopology(topologyByStartupSlot[slot]);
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
		Debug.WriteLine("x64.AP: online (parked): ", activeCount - 1);
		Debug.WriteLineM1("I", "smp", "x64_scheduler.processors_parked", "count", (ulong)(activeCount - 1));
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
		for (var attempt = 0u; BareMetal.Scheduler.StartedProcessorCount != ProcessorCount; attempt++)
		{
			if (attempt >= PollLimit)
			{
				Debug.WriteLineM1("E", "smp", "x64_scheduler.start_timeout");
				Debug.Fatal();
			}
			Native.Pause();
		}
		Debug.WriteLine("x64.AP: secondary scheduler enabled");
		Debug.WriteLineM1("I", "smp", "x64_scheduler.enabled");
	}

	[NoSafePoint]
	private static void EnterManagedMode()
	{
		var id = (uint)((Native.CpuIdRBX(1, 0) >> 24) & 0xFF);
		var startupSlot = LimineProcessorValidator.GetSlot(slots, id);
		if (startupSlot <= 0 || startupSlot >= ready.Length ||
			Interlocked.CompareExchange(ref ready[startupSlot], 0, 0) < 0)
			ParkRejectedProcessor();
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

		topologyByStartupSlot[startupSlot] = X64ProcessorTopology.ReadCurrentProcessor(startupSlot, id);
		if (Interlocked.CompareExchange(ref ready[startupSlot], 1, 0) != 0)
			ParkRejectedProcessor();
		while (Interlocked.CompareExchange(ref release, 0, 0) == 0)
			Native.Pause();

		var slot = LimineProcessorValidator.GetSlot(slots, id);
		if (slot <= 0 || slot >= ProcessorCount)
			ParkRejectedProcessor();
		Native.Cli();
		TlbShootdown.RegisterProcessor();
		BareMetal.Scheduler.Start();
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
