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
	private static int[] ready;
	private static int release;
	private static Pointer apicMapping;
	private static ulong apicPhysical;
	private static ulong pat;
	private static byte memoryType;
	private static ulong root;
	private static ulong pagingMode;
	private static uint[] timerCounts;

	internal static int ProcessorCount { get; private set; } = 1;
	internal static bool IsEnabled { get; private set; }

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
		ProcessorInformation.InitializeTopology((int)count);
		for (var index = 0u; index < count; index++)
		{
			var id = new Pointer(cpus.Load64(index * 8)).Load32(4);
			var slot = LimineProcessorValidator.GetSlot(slots, id);
			if (slot < 0 || slot >= ids.Length)
				Debug.Fatal();
			ids[slot] = (int)id;
			ProcessorInformation.SetTopology(ProcessorTopologyInfo.CreateUnknown(slot, id));
		}
		ProcessorInformation.SetTopology(X64ProcessorTopology.ReadCurrentProcessor(0, bspId));
		ready = new int[(int)count];
		timerCounts = new uint[(int)count];
		TlbShootdown.Initialize(ids, apicMapping, apicPhysical, pat, memoryType);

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
		LimineSecondaryProcessors.ProtectStartupResources(trampolinePhysical.ToUInt64() & ~0xFFFUL, stacks);
		for (var index = 0u; index < count; index++)
		{
			var info = new Pointer(cpus.Load64(index * 8));
			var id = info.Load32(4);
			if (id == bspId)
				continue;
			var slot = LimineProcessorValidator.GetSlot(slots, id);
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
			for (var attempt = 0u; attempt < PollLimit && Interlocked.CompareExchange(ref ready[slot], 0, 0) == 0; attempt++)
				Native.Pause();
			if (Interlocked.CompareExchange(ref ready[slot], 0, 0) != 1 ||
				Native.CmpXChgLoad32((handoff + 16).ToInt64(), 0, 0) != 1 || handoff.Load64(40) != (stack + StackSize).ToUInt64())
			{
				Debug.WriteLineM1("E", "smp", "x64_scheduler.processor_start_failed", "apic_id", (ulong)id);
				Debug.Fatal();
			}
		}
		ProcessorCount = (int)count;
		IsEnabled = true;
		Debug.WriteLine("x64.AP: online (parked): ", count - 1);
		Debug.WriteLineM1("I", "smp", "x64_scheduler.processors_parked", "count", count - 1);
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
		var slot = LimineProcessorValidator.GetSlot(slots, id);
		const ulong requiredFeatures = (1UL << 24) | (1UL << 25) | (1UL << 26);
		if (slot <= 0 || slot >= ready.Length || (Native.GetCR3() & 0x000FFFFFFFFFF000UL) != root ||
			(Native.GetCR4() & (1UL << 12)) != pagingMode || (Native.CpuIdRDX(1, 0) & requiredFeatures) != requiredFeatures ||
			!LocalAPIC.MatchesSecondaryMtrr(apicPhysical, pat, memoryType))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.processor_invalid");
			Debug.Fatal();
		}
		SSE.Setup();
		Native.Invlpg(apicMapping.ToUInt64());
		if ((apicMapping.Load32(0x20) >> 24) != id || !LocalAPIC.IsSecondaryProcessorQuiescent(apicMapping) ||
			!LocalAPIC.TryCalibrateSchedulerTimer(apicMapping, InterruptVector.SchedulerTimer, out timerCounts[slot]))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.apic_or_calibration_failed");
			Debug.Fatal();
		}
		ProcessorInformation.SetTopology(X64ProcessorTopology.ReadCurrentProcessor(slot, id));
		Interlocked.Exchange(ref ready[slot], 1);
		while (Interlocked.CompareExchange(ref release, 0, 0) == 0)
			Native.Pause();
		if (!IDT.SetupProcessor())
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.interrupt_table_unavailable");
			Debug.Fatal();
		}
		Native.Cli();
		if (!LocalAPIC.StartSchedulerTimer(apicMapping, timerCounts[slot]))
		{
			Debug.WriteLineM1("E", "smp", "x64_scheduler.apic_timer_unavailable");
			Debug.Fatal();
		}
		TlbShootdown.RegisterProcessor();
		BareMetal.Scheduler.Start();
		Debug.Fatal();
	}
}
