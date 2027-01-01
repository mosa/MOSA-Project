// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.UnitTests.Optimization;

namespace Mosa.BareMetal.TestWorld.x64;

public static class Boot
{
	public static void Main()
	{
		Debug.WriteLine("Boot::Main()");
		if (Mosa.BareMetal.TestWorld.HardwareSmoke.RunIfRequested("x64"))
			return;

		Console.BackgroundColor = ConsoleColor.Blue;
		Console.ForegroundColor = ConsoleColor.White;
		Console.Clear();
		Console.WriteLine("Mosa.BareMetal.TextWorld.x64");
		Console.WriteLine();

		BootOptions.SetupStaticOptions();
		if (BootOptions.IsValue("scheduler-lock-stress-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			if (!Mosa.Kernel.BareMetal.x64.LocalAPIC.TestDirectMapping())
			{
				Debug.WriteLine("##FAIL## x64 direct mapping and alias audit");
				Debug.Fatal();
			}

			Debug.WriteLine("x64.alias_audit passed");
			SchedulerLockStressProbe.Prepare();
			Scheduler.Start();
			Debug.Fatal();
		}

		if (BootOptions.IsValue("scheduler-placement-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			SchedulerPlacementProbe.Prepare();
			Scheduler.Start();
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-exception-filter-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			ExceptionFilterSerialProbe.Run();
			while (true)
				Mosa.Runtime.x64.Native.Hlt();
		}

		if (BootOptions.IsValue("x64-wakeup-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			var slots = Scheduler.ProcessorSlotCount;
			wakeupRoundCount = BootOptions.IsValue("x64-wakeup-soak", "1") ? 32768 : 32;
			wakeupRequests = new SystemCallRequest[slots];
			wakeupSleeperThreads = new uint[slots];
			wakeupSleeperReady = new int[slots];
			wakeupSleeperCompleted = new int[slots];
			wakeupSleeperRelease = new int[slots];
			Scheduler.CreateThreadOnProcessor(WakeupProbe, 0, "x64 wakeup validation");
			Scheduler.CreateThread(WakeupWarmupWorker);
			for (var slot = 1; slot < slots; slot++)
				wakeupSleeperThreads[slot] = Scheduler.CreateThreadOnProcessor(WakeupSleeper, slot);
			Scheduler.Start();
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-topology-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			var slotCount = ProcessorInformation.TopologySlotCount;
			if (slotCount != Platform.GetProcessorCount() || Environment.ProcessorCount != 0)
			{
				Debug.WriteLine("topology.prestart_count_mismatch slots=" + slotCount + " platform=" + Platform.GetProcessorCount() + " started=" + Environment.ProcessorCount);
				Debug.Fatal();
			}

			Debug.WriteLine("topology.summary slots=" + slotCount + " platform=" + Platform.GetProcessorCount() + " started=" + Environment.ProcessorCount);
			for (var slot = 0; slot < slotCount; slot++)
			{
				var processor = ProcessorInformation.GetTopology(slot);
				if (processor.Slot != slot || processor.ApicId == ProcessorTopologyInfo.UnknownId)
				{
					Debug.WriteLine("topology.slot_invalid slot=" + slot);
					Debug.Fatal();
				}

				for (var previous = 0; previous < slot; previous++)
				{
					if (ProcessorInformation.GetTopology(previous).ApicId == processor.ApicId)
					{
						Debug.WriteLine("topology.duplicate_apic_id slot=" + slot + " apic_id=" + processor.ApicId);
						Debug.Fatal();
					}
				}

				Debug.WriteLine("topology.slot slot=" + slot + " apic_id=" + processor.ApicId + " package=" + processor.PackageId +
					" core=" + processor.CoreId + " sibling=" + processor.SiblingIndex + " group=" + processor.SiblingGroup +
					" rank=" + processor.PlacementRank + " type=" + processor.CoreType + " l1d=" + processor.L1DataCacheBytes +
					" l1i=" + processor.L1InstructionCacheBytes + " l2=" + processor.L2CacheBytes);
			}

			if (BootOptions.IsValue("x64-ap-before-registration-test", "1") || BootOptions.IsValue("x64-ap-after-registration-test", "1"))
			{
				for (var index = 0; index < slotCount; index++)
					Scheduler.CreateThread(TopologyUnpinnedWorker);
				topologyBeforePinnedThread = Scheduler.CreateThreadOnProcessor(TopologyBeforePinnedWorker, 1, "before revocation");
				if (BootOptions.IsValue("x64-ap-worker-before-revocation-test", "1") &&
					Scheduler.CreateProcessorWorkerOnProcessor(TopologyUnexpectedWorker, 1, "early-worker") == null)
					Debug.Fatal();
			}
			Scheduler.CreateThreadOnProcessor(TopologyStartedProbe, 0, "x64 topology validation");
			Scheduler.Start();
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-interrupt-test", "1"))
		{
			if (!Mosa.Kernel.BareMetal.x64.IDT.TestInterrupt())
			{
				Console.WriteLine("MOSA X64 ERROR: interrupt probe failed");
				Debug.Fatal();
			}
			Console.WriteLine("MOSA X64 INTERRUPT PROBE OK");

			if (!Mosa.Kernel.BareMetal.x64.IDT.TestHardwareInterrupt())
			{
				Console.WriteLine("MOSA X64 ERROR: hardware interrupt probe failed");
				Debug.Fatal();
			}
			Console.WriteLine("MOSA X64 HARDWARE IRQ PROBE OK");

			var interruptState = Platform.Interrupt.SaveAndDisable();
			var previousAddress = Mosa.Runtime.x64.Native.In32(0xCF8);
			Mosa.Runtime.x64.Native.Out32(0xCF8, 0x80000000);
			var configurationAddress = Mosa.Runtime.x64.Native.In32(0xCF8);
			Mosa.Runtime.x64.Native.Out32(0xCF8, previousAddress);
			Platform.Interrupt.Restore(interruptState);
			if (configurationAddress != 0x80000000)
			{
				Console.WriteLine("MOSA X64 ERROR: 32-bit port input probe failed");
				Debug.Fatal();
			}
			Console.WriteLine("MOSA X64 32-BIT PORT INPUT PROBE OK");

			if (!Mosa.Kernel.BareMetal.x64.LocalAPIC.TryInspectBootstrap(out var apicBase, out var pat) ||
				apicBase != 0xFEE00000UL || pat != 0x0000010500070406UL)
			{
				BootSettings.EnableDebugOutput = true;
				Debug.Enable();
				Debug.WriteLine("x64 APIC base: ", new Hex(apicBase));
				Debug.WriteLine("x64 PAT: ", new Hex(pat));
				Console.WriteLine("MOSA X64 ERROR: APIC MSR probe failed");
				Debug.Fatal();
			}
			Console.WriteLine("MOSA X64 APIC MSR PROBE OK");
			if (!ProcessorInformation.IsAvailable)
			{
				Console.WriteLine("MOSA X64 ERROR: ACPI processor inventory unavailable");
				Debug.Fatal();
			}
			Console.WriteLine("MOSA X64 ACPI ENABLED CPUS: " + ProcessorInformation.FirmwareEnabled);
			if (BootSettings.EnableSecondaryProcessors && Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.IsRequested)
			{
				if (!Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.IsAvailable)
				{
					Console.WriteLine("MOSA X64 ERROR: Limine parked processor inventory unavailable");
					Debug.Fatal();
				}
				Console.WriteLine("MOSA X64 LIMINE PARKED CPUS: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ParkedCount);
				if (BootOptions.IsValue("x64-ap-quarantine", "1"))
					Console.WriteLine("MOSA X64 QUARANTINED CPUS: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.QuarantinedCount);
				if (BootOptions.IsValue("x64-ap-managed-test", "1"))
					Console.WriteLine("MOSA X64 MANAGED AP PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ManagedProbeCount);
				if (BootOptions.IsValue("x64-ap-parallel-test", "1"))
					Console.WriteLine("MOSA X64 PARALLEL AP PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ParallelProbeCount);
				if (BootOptions.IsValue("x64-ap-interrupt-test", "1"))
					Console.WriteLine("MOSA X64 AP INTERRUPT PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ManagedProbeCount);
				if (BootOptions.IsValue("x64-ap-mtrr-test", "1"))
					Console.WriteLine("MOSA X64 AP MTRR PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ManagedProbeCount);
				if (BootOptions.IsValue("x64-ap-apic-register-test", "1"))
					Console.WriteLine("MOSA X64 AP APIC REGISTER PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ManagedProbeCount);
				if (BootOptions.IsValue("x64-ap-ipi-test", "1"))
					Console.WriteLine("MOSA X64 AP IPI PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ManagedProbeCount);
				if (!Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.TestBootloaderFrameProtection())
				{
					Console.WriteLine("MOSA X64 ERROR: Limine frame protection failed");
					Debug.Fatal();
				}
				Console.WriteLine("MOSA X64 LIMINE FRAME PROTECTION OK");
			}

			if (!Mosa.Kernel.BareMetal.x64.LocalAPIC.TestDirectMapping())
			{
				Console.WriteLine("MOSA X64 ERROR: direct mapping verification failed");
				Debug.Fatal();
			}
			Console.WriteLine("MOSA X64 DIRECT MAPPING PROBE OK");
			if (Mosa.Kernel.BareMetal.x64.LocalAPIC.HasUncachedDirectMapping())
				Console.WriteLine("MOSA X64 APIC MAPPING CANDIDATE");
			else
				Console.WriteLine("MOSA X64 APIC MAPPING UNAVAILABLE");
			if (!Mosa.Kernel.BareMetal.x64.LocalAPIC.TryAuditCacheAliases(out var aliases, out var conflicts))
			{
				Console.WriteLine("MOSA X64 ERROR: APIC cache alias audit incomplete");
				Debug.Fatal();
			}
			Console.WriteLine("MOSA X64 APIC ALIASES: " + aliases + " CONFLICTS: " + conflicts);
			var debugOutput = BootSettings.EnableDebugOutput;
			var debugEnabled = Debug.IsEnabled;
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			if (Mosa.Kernel.BareMetal.x64.LocalAPIC.TryInspectMtrr(out var memoryType))
				Console.WriteLine("MOSA X64 APIC BSP MTRR TYPE: " + memoryType);
			else
				Console.WriteLine("MOSA X64 APIC BSP MTRR UNAVAILABLE");
			if (!Mosa.Kernel.BareMetal.x64.LocalAPIC.TryAuditEffectiveUncachedAliases(out var allUncached))
				Console.WriteLine("MOSA X64 APIC BSP EFFECTIVE UC AUDIT UNAVAILABLE");
			else if (allUncached)
				Console.WriteLine("MOSA X64 APIC BSP EFFECTIVE UC AUDIT PROVEN");
			else
				Console.WriteLine("MOSA X64 APIC BSP EFFECTIVE UC AUDIT INCONCLUSIVE");
			Debug.IsEnabled = debugEnabled;
			BootSettings.EnableDebugOutput = debugOutput;
		}

		if (BootOptions.IsValue("x64-apic-register-test", "1"))
		{
			var debugOutput = BootSettings.EnableDebugOutput;
			var debugEnabled = Debug.IsEnabled;
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			var registerProbePassed = Mosa.Kernel.BareMetal.x64.LocalAPIC.TestBootstrapRegisters();
			if (BootOptions.IsValue("x64-apic-register-failure-test", "1"))
			{
				if (registerProbePassed)
					Console.WriteLine("MOSA X64 ERROR: unsafe APIC register probe was accepted");
				else
					Console.WriteLine("MOSA X64 APIC REGISTER PROBE REJECTED");
				Debug.Fatal();
			}
			if (!registerProbePassed)
			{
				Console.WriteLine("MOSA X64 ERROR: APIC register probe unavailable or failed");
				Debug.Fatal();
			}
			Debug.IsEnabled = debugEnabled;
			BootSettings.EnableDebugOutput = debugOutput;
			Console.WriteLine("MOSA X64 APIC REGISTER PROBE OK");
		}

		if (BootOptions.IsValue("x64-protected-mapping-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			Console.WriteLine("MOSA X64 PROTECTED MAPPING PROBE START");
			Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.TestProtectedMappingFailure();
			Console.WriteLine("MOSA X64 ERROR: protected mapping change returned");
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-noncanonical-mapping-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			Console.WriteLine("MOSA X64 NONCANONICAL MAPPING PROBE START");
			Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.TestNonCanonicalMappingFailure();
			Console.WriteLine("MOSA X64 ERROR: non-canonical mapping change returned");
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-protected-frame-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			Console.WriteLine("MOSA X64 PROTECTED FRAME PROBE START");
			Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.TestProtectedFrameFailure();
			Console.WriteLine("MOSA X64 ERROR: protected frame release returned");
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-scheduler-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();

			Console.WriteLine((Mosa.Runtime.x64.Native.GetCR4() & (1UL << 18)) != 0
				? "MOSA X64 XSAVE ENABLED" : "MOSA X64 XSAVE DISABLED");

			firstWorkerState = BootPageAllocator.AllocatePage();
			secondWorkerState = BootPageAllocator.AllocatePage();
			thirdWorkerState = BootPageAllocator.AllocatePage();
			Mosa.Runtime.x64.ExtendedState.Save(firstWorkerState.ToUInt64());
			Mosa.Runtime.x64.ExtendedState.Save(secondWorkerState.ToUInt64());
			firstWorkerState.Store32(24, 0x3F80);
			secondWorkerState.Store32(24, 0x5F80);
			firstWorkerState.Store64(400, 0x1122334455667788UL);
			firstWorkerState.Store64(408, 0x99AABBCCDDEEFF00UL);
			secondWorkerState.Store64(400, 0xFEDCBA9876543210UL);
			secondWorkerState.Store64(408, 0x0123456789ABCDEFUL);

			schedulerResponse = new object();
			firstSchedulerThread = Scheduler.CreateThread(SchedulerFirstWorker);
			Scheduler.CreateThread(SchedulerSecondWorker);
			Mosa.Runtime.x64.Native.Out8(0x21, (byte)(Mosa.Runtime.x64.Native.In8(0x21) & 0xFE));
			Console.WriteLine("MOSA X64 SCHEDULER PROBE START");
			Scheduler.Start();
			Console.WriteLine("MOSA X64 ERROR: scheduler start returned");
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-interrupt-return-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			TestInterruptReturn();
			Console.WriteLine("MOSA X64 ERROR: interrupt return returned");
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-page-fault-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			Console.WriteLine("MOSA X64 PAGE FAULT PROBE START");
			var value = Intrinsic.Load8(Pointer.Zero);
			Console.WriteLine("MOSA X64 ERROR: page fault did not occur");
			Debug.WriteLine("Unexpected null-page value: ", (ulong)value);
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-unexpected-vector-test", "1"))
		{
			BootSettings.EnableDebugOutput = true;
			Debug.Enable();
			Console.WriteLine("MOSA X64 UNEXPECTED VECTOR PROBE START");
			Mosa.Runtime.x64.Native.Int(200);
			Console.WriteLine("MOSA X64 ERROR: unexpected vector returned");
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x64-ap-startup-test", "1"))
		{
			Console.WriteLine("MOSA X64 AP STARTUP PROBE OK");
			while (true)
				Mosa.Runtime.x64.Native.Hlt();
		}

		Division.DivisionBy7(254u);

		//InterruptManager.SetHandler(ProcessInterrupt);

		//StartThreading();

		// Will never get here!
		//Debug.WriteLine("ERROR: Thread Start Failure");

		Debug.WriteLine("ERROR: Done!");
		Debug.Fatal();
	}

	private static uint firstSchedulerThread;
	private static uint thirdSchedulerThread;
	private static int firstWorkerRunning;
	private static int secondWorkerRunning;
	private static int firstWorkerResumed;
	private static int thirdWorkerRan;
	private static int schedulerRequestPublished;
	private static Pointer firstWorkerState;
	private static Pointer secondWorkerState;
	private static Pointer thirdWorkerState;
	private static SystemCallRequest schedulerRequest;
	private static object schedulerResponse;
	private static uint wakeupStart;
	private static uint wakeupElapsed;
	private static int wakeupWorkerSlot;
	private static int wakeupWorkerRunning;
	private static int wakeupWarmupRan;
	private static int wakeupRelease;
	private static int wakeupPinnedRan;
	private static int wakeupRoundCount;
	private static SystemCallRequest[] wakeupRequests;
	private static uint[] wakeupSleeperThreads;
	private static int[] wakeupSleeperReady;
	private static int[] wakeupSleeperCompleted;
	private static int[] wakeupSleeperRelease;
	private static uint wakeupSleeperStart;
	private static uint wakeupSleeperElapsed;

	private static void WakeupProbe()
	{
		var frequency = Platform.GetPerformanceCounterFrequency();
		var mask = Platform.GetPerformanceCounterMask();
		if (Scheduler.ProcessorSlotCount < 2 || frequency == 0)
			Debug.Fatal();
		var waitStart = Platform.ReadPerformanceCounter();
		while (Interlocked.CompareExchange(ref wakeupWarmupRan, 0, 0) == 0)
		{
			if (((Platform.ReadPerformanceCounter() - waitStart) & mask) > frequency * 2)
				Debug.Fatal();
		}
		for (var slot = 1; slot < Scheduler.ProcessorSlotCount; slot++)
		{
			waitStart = Platform.ReadPerformanceCounter();
			while (Interlocked.CompareExchange(ref wakeupSleeperReady[slot], 0, 0) == 0 || !Scheduler.IsProcessorIdle(slot))
			{
				if (((Platform.ReadPerformanceCounter() - waitStart) & mask) > frequency * 2)
					Debug.Fatal();
			}
		}
		var virtualPage = VirtualPageAllocator.ReservePage();
		var physicalPage = PageFrameAllocator.Allocate();
		if (physicalPage.IsNull)
			Debug.Fatal();
		PageTable.MapVirtualAddressToPhysical(virtualPage, physicalPage);
		Debug.WriteLine("wakeup.halted_tlb=1");

		Debug.IsEnabled = false;
		wakeupStart = Platform.ReadPerformanceCounter();
		Scheduler.CreateThread(WakeupWorker);
		waitStart = Platform.ReadPerformanceCounter();
		while (Interlocked.CompareExchange(ref wakeupWorkerRunning, 0, 0) == 0)
		{
			if (((Platform.ReadPerformanceCounter() - waitStart) & mask) > frequency * 2)
			{
				Debug.IsEnabled = true;
				Debug.Fatal();
			}
		}
		Debug.IsEnabled = true;

		var sent = Scheduler.GetWakeupsSent(1);
		Scheduler.CreateThreadOnProcessor(WakeupPinnedWorker, 1);
		if (Scheduler.GetWakeupsSent(1) != sent || wakeupWorkerSlot != 1 ||
			Scheduler.GetWakeupsReceived(1) == 0 || Scheduler.GetWakeupsWhileBusy(1) != 0)
		{
			Debug.WriteLine("wakeup.failure elapsed_ticks=", (ulong)wakeupElapsed);
			Debug.WriteLine("wakeup.failure slot=", (ulong)wakeupWorkerSlot);
			Debug.WriteLine("wakeup.failure sent=", (ulong)sent);
			Debug.WriteLine("wakeup.failure received=", (ulong)Scheduler.GetWakeupsReceived(1));
			Debug.WriteLine("wakeup.failure busy=", (ulong)Scheduler.GetWakeupsWhileBusy(1));
			Debug.Fatal();
		}
		Interlocked.Exchange(ref wakeupRelease, 1);
		waitStart = Platform.ReadPerformanceCounter();
		while (Interlocked.CompareExchange(ref wakeupPinnedRan, 0, 0) == 0)
		{
			if (((Platform.ReadPerformanceCounter() - waitStart) & mask) > frequency * 2)
			{
				Debug.WriteLine("wakeup.pinned_timeout");
				Debug.Fatal();
			}
		}
		for (var slot = 1; slot < Scheduler.ProcessorSlotCount; slot++)
		{
			if (!Scheduler.TryGetThread(wakeupSleeperThreads[slot], out var sleeper))
				Debug.Fatal();
			var maximumWakeupTicks = 0u;
			var ipiRounds = 0;
			var noIpiRounds = 0;
			for (var round = 1; round <= wakeupRoundCount; round++)
			{
				waitStart = Platform.ReadPerformanceCounter();
				while (Interlocked.CompareExchange(ref wakeupSleeperReady[slot], 0, 0) < round ||
					sleeper.Status != ThreadStatus.Sleeping || !Scheduler.IsProcessorIdle(slot))
				{
					if (((Platform.ReadPerformanceCounter() - waitStart) & mask) > frequency * 2)
					{
						Debug.WriteLine("wakeup.ready_timeout slot=" + slot + " round=" + round + " ready=" + wakeupSleeperReady[slot] + " status=" + (int)sleeper.Status);
						Debug.Fatal();
					}
				}
				var beforeSent = Scheduler.GetWakeupsSent(slot);
				var beforeReceived = Scheduler.GetWakeupsReceived(slot);
				wakeupSleeperStart = Platform.ReadPerformanceCounter();
				if (!Scheduler.TryCompleteSystemCall(wakeupRequests[slot], null) ||
					Scheduler.TryCompleteSystemCall(wakeupRequests[slot], null))
				{
					Debug.WriteLine("wakeup.completion_invalid slot=" + slot + " round=" + round);
					Debug.Fatal();
				}
				waitStart = Platform.ReadPerformanceCounter();
				while (Interlocked.CompareExchange(ref wakeupSleeperCompleted[slot], 0, 0) < round)
				{
					if (((Platform.ReadPerformanceCounter() - waitStart) & mask) > frequency * 2)
					{
						Debug.WriteLine("wakeup.completion_timeout slot=" + slot + " round=" + round);
						Debug.Fatal();
					}
				}
				var sentDelta = Scheduler.GetWakeupsSent(slot) - beforeSent;
				var receivedDelta = Scheduler.GetWakeupsReceived(slot) - beforeReceived;
				if (sentDelta == 1 && receivedDelta == 1)
					ipiRounds++;
				else if (sentDelta == 0 && receivedDelta == 0)
					noIpiRounds++;
				else
				{
					Debug.WriteLine("wakeup.counter_mismatch slot=" + slot + " round=" + round + " sent_delta=" + sentDelta + " received_delta=" + receivedDelta);
					Debug.Fatal();
				}

				if (Scheduler.GetWakeupsWhileBusy(slot) != 0)
				{
					Debug.WriteLine("wakeup.busy_interrupt slot=" + slot + " round=" + round);
					Debug.Fatal();
				}

				if (wakeupSleeperElapsed > maximumWakeupTicks)
					maximumWakeupTicks = wakeupSleeperElapsed;
				Interlocked.Exchange(ref wakeupSleeperRelease[slot], round);
				if (wakeupRoundCount > 32 && round % 4096 == 0)
					Debug.WriteLine("wakeup.progress slot=" + slot + " round=" + round);
			}
			Debug.WriteLine("wakeup.sleeper_max_ticks=", (ulong)maximumWakeupTicks);
			Debug.WriteLine("wakeup.slot slot=" + slot + " rounds=" + wakeupRoundCount + " ipi_rounds=" + ipiRounds +
				" no_ipi_rounds=" + noIpiRounds + " sent=" + Scheduler.GetWakeupsSent(slot) +
				" received=" + Scheduler.GetWakeupsReceived(slot) + " busy=" + Scheduler.GetWakeupsWhileBusy(slot));
			Debug.WriteLine("wakeup.slot_verified=", (ulong)slot);
		}

		for (var slot = 1; slot < Scheduler.ProcessorSlotCount; slot++)
		{
			waitStart = Platform.ReadPerformanceCounter();
			while (!Scheduler.IsProcessorIdle(slot))
			{
				if (((Platform.ReadPerformanceCounter() - waitStart) & mask) > frequency * 2)
					Debug.Fatal();
			}
		}

		Debug.IsEnabled = false;
		var allocationStart = Platform.ReadPerformanceCounter();
		var stack = VirtualPageAllocator.ReservePages(8);
		VirtualPageAllocator.AllocatePages(stack, 8);
		var allocationElapsed = (Platform.ReadPerformanceCounter() - allocationStart) & mask;
		Debug.IsEnabled = true;

		Debug.WriteLine("wakeup.stack_allocation_ticks=", (ulong)allocationElapsed);
		Debug.WriteLine("wakeup.elapsed_ticks=", (ulong)wakeupElapsed);
		Debug.WriteLine("wakeup.frequency=", (ulong)frequency);
		Debug.WriteLine("wakeup.sent=", (ulong)sent);
		Debug.WriteLine("wakeup.busy=", (ulong)Scheduler.GetWakeupsWhileBusy(1));
		Debug.WriteLine("##PASS##");
		while (true)
			Mosa.Runtime.x64.Native.Hlt();
	}

	private static void WakeupWorker()
	{
		wakeupElapsed = (Platform.ReadPerformanceCounter() - wakeupStart) & Platform.GetPerformanceCounterMask();
		wakeupWorkerSlot = Platform.Scheduler.GetProcessorIndex();
		Interlocked.Exchange(ref wakeupWorkerRunning, 1);
		while (Interlocked.CompareExchange(ref wakeupRelease, 0, 0) == 0)
			Mosa.Runtime.x64.Native.Pause();
	}

	private static void WakeupPinnedWorker() => Interlocked.Exchange(ref wakeupPinnedRan, 1);

	private static void WakeupWarmupWorker() => Interlocked.Exchange(ref wakeupWarmupRan, 1);

	private static void WakeupSleeper()
	{
		var slot = Platform.Scheduler.GetProcessorIndex();
		for (var round = 1; round <= wakeupRoundCount; round++)
		{
			var request = Scheduler.BeginSystemCall();
			wakeupRequests[slot] = request;
			Interlocked.Exchange(ref wakeupSleeperReady[slot], round);
			Scheduler.WaitSystemCall(request);
			wakeupSleeperElapsed = (Platform.ReadPerformanceCounter() - wakeupSleeperStart) & Platform.GetPerformanceCounterMask();
			Interlocked.Exchange(ref wakeupSleeperCompleted[slot], round);
			while (Interlocked.CompareExchange(ref wakeupSleeperRelease[slot], 0, 0) < round)
				Mosa.Runtime.x64.Native.Pause();
		}
	}

	private static int topologyUnpinnedWorkers;
	private static uint topologyBeforePinnedThread;
	private static int topologyBeforePinnedProcessor = -1;
	private static int topologyAfterPinnedProcessor = -1;
	private static int topologyRecyclablePinnedProcessor = -1;

	private static void TopologyUnpinnedWorker() => Interlocked.Increment(ref topologyUnpinnedWorkers);
	private static void TopologyBeforePinnedWorker() => Interlocked.Exchange(ref topologyBeforePinnedProcessor, Platform.Scheduler.GetProcessorIndex());
	private static void TopologyAfterPinnedWorker() => Interlocked.Exchange(ref topologyAfterPinnedProcessor, Platform.Scheduler.GetProcessorIndex());
	private static void TopologyRecyclablePinnedWorker() => Interlocked.Exchange(ref topologyRecyclablePinnedProcessor, Platform.Scheduler.GetProcessorIndex());
	private static void TopologyUnexpectedWorker() => Debug.Fatal();

	private static void TopologyStartedProbe()
	{
		var slotCount = ProcessorInformation.TopologySlotCount;
		var revokedProbe = BootOptions.IsValue("x64-ap-before-registration-test", "1") || BootOptions.IsValue("x64-ap-after-registration-test", "1");
		var expectedStarted = slotCount - (revokedProbe ? 1 : 0);
		if (slotCount != Platform.GetProcessorCount() || expectedStarted != Environment.ProcessorCount)
		{
			Debug.WriteLine("topology.started_count_mismatch slots=" + slotCount + " platform=" + Platform.GetProcessorCount() + " started=" + Environment.ProcessorCount);
			Debug.Fatal();
		}

		Debug.WriteLine("topology.started slots=" + slotCount + " started=" + Environment.ProcessorCount);
		for (var slot = 1; slot < slotCount; slot++)
		{
			if (revokedProbe && slot == 1)
				continue;
			for (var attempt = 0u; attempt < 20000000 && Scheduler.GetProcessorIdleClockTicks(slot) == 0; attempt++)
				Mosa.Runtime.x64.Native.Pause();

			var idleTicks = Scheduler.GetProcessorIdleClockTicks(slot);
			if (idleTicks == 0)
			{
				Debug.WriteLine("topology.idle_timeout slot=" + slot);
				Debug.Fatal();
			}

			Debug.WriteLine("topology.idle slot=" + slot + " ticks=" + idleTicks);
		}

		for (var slot = 0; slot < slotCount; slot++)
		{
			if (revokedProbe && slot == 1)
				continue;

			var before = Scheduler.GetProcessorClockTicks(slot);
			for (var attempt = 0u; attempt < 20000000 && Scheduler.GetProcessorClockTicks(slot) == before; attempt++)
				Mosa.Runtime.x64.Native.Pause();

			var after = Scheduler.GetProcessorClockTicks(slot);
			if (after == before)
			{
				var interruptState = Platform.Interrupt.SaveAndDisable();
				var picMask = Mosa.Runtime.x64.Native.In8(0x21);
				Platform.Interrupt.Restore(interruptState);
				Debug.WriteLine("topology.tick_timeout slot=" + slot + " ticks=" + before + " interrupt_state=" + interruptState + " pic_mask=" + picMask);
				Debug.Fatal();
			}

			Debug.WriteLine("topology.tick slot=" + slot + " before=" + before + " after=" + after);
		}

		if (revokedProbe)
		{
			var afterThread = Scheduler.CreateThreadOnProcessor(TopologyAfterPinnedWorker, 1, "after revocation");
			var recyclableThread = Scheduler.CreateRecyclableThreadOnProcessor(TopologyRecyclablePinnedWorker, 1, "recyclable after revocation");
			if (Scheduler.CreateProcessorWorkerOnProcessor(TopologyUnexpectedWorker, 1, "unexpected processor worker") != null)
				Debug.Fatal();
			Scheduler.TryGetThread(topologyBeforePinnedThread, out var beforeThread);
			Scheduler.TryGetThread(afterThread, out var redirectedThread);
			for (var attempt = 0u; attempt < 100000 && (Interlocked.CompareExchange(ref topologyUnpinnedWorkers, 0, 0) != slotCount ||
				beforeThread.Status != ThreadStatus.Terminated || redirectedThread.Status != ThreadStatus.Terminated || recyclableThread.Status != ThreadStatus.Terminated); attempt++)
				Platform.Scheduler.Yield();
			if (Interlocked.CompareExchange(ref topologyUnpinnedWorkers, 0, 0) != slotCount || beforeThread.Status != ThreadStatus.Terminated ||
				redirectedThread.Status != ThreadStatus.Terminated || recyclableThread.Status != ThreadStatus.Terminated ||
				Interlocked.CompareExchange(ref topologyBeforePinnedProcessor, 0, 0) != 0 || Interlocked.CompareExchange(ref topologyAfterPinnedProcessor, 0, 0) != 0 ||
				Interlocked.CompareExchange(ref topologyRecyclablePinnedProcessor, 0, 0) != 0)
				Debug.Fatal();
			Debug.WriteLine("topology.revoked_pinned_ok");
			var physical = PageFrameAllocator.Allocate();
			var address = VirtualPageAllocator.ReservePage();
			if (physical.IsNull || address.IsNull)
				Debug.Fatal();
			PageTable.MapVirtualAddressToPhysical(address, physical);
			address.Store32(0, 0x12345678);
			if (address.Load32() != 0x12345678)
				Debug.Fatal();
			PageTable.MapVirtualAddressToPhysical(address, Pointer.Zero, false);
			PageFrameAllocator.Release(physical, 1);
			Debug.WriteLine("topology.revoked_mapping_ok");
		}

		if (expectedStarted > 1)
		{
			var visits = new int[256];
			var iterationsBySlot = new int[slotCount];
			Scheduler.ParallelFor(0, visits.Length, index =>
			{
				Interlocked.Increment(ref visits[index]);
				Interlocked.Increment(ref iterationsBySlot[Platform.Scheduler.GetProcessorIndex()]);
				Platform.Scheduler.Yield();
			});

			for (var index = 0; index < visits.Length; index++)
			{
				if (visits[index] != 1)
					Debug.Fatal();
			}

			var participatingSlots = 0;
			for (var slot = 0; slot < slotCount; slot++)
			{
				if (iterationsBySlot[slot] != 0)
					participatingSlots++;

				Debug.WriteLine("topology.parallel slot=" + slot + " iterations=" + iterationsBySlot[slot]);
			}

			if (participatingSlots < 2)
				Debug.Fatal();

			var workersBySlot = new int[slotCount];
			for (var index = (uint)slotCount; index < Scheduler.ThreadSlotCount; index++)
			{
				Scheduler.TryGetThread(index, out var thread);
				if (thread.ProcessorWorker && thread.Status != ThreadStatus.Empty)
					workersBySlot[thread.ProcessorIndex]++;
			}
			for (var slot = 0; slot < slotCount; slot++)
			{
				var expected = revokedProbe && slot == 1 ? 0 : 1;
				if (workersBySlot[slot] != expected)
					Debug.Fatal();
			}
			Debug.WriteLine("topology.parallel_workers_ok");
		}
		else if (revokedProbe)
		{
			var iterations = 0;
			Scheduler.ParallelFor(0, 32, index => Interlocked.Increment(ref iterations));
			if (iterations != 32)
				Debug.Fatal();
		}
		if (revokedProbe)
			Debug.WriteLine("topology.revoked_work_ok");

		Debug.WriteLine("##PASS##");
		while (true)
			Mosa.Runtime.x64.Native.Hlt();
	}

	private static void SchedulerFirstWorker()
	{
		Mosa.Runtime.x64.ExtendedState.Restore(firstWorkerState.ToUInt64());
		Interlocked.Exchange(ref firstWorkerRunning, 1);
		while (Interlocked.CompareExchange(ref secondWorkerRunning, 0, 0) == 0)
		{
		}
		CheckSchedulerState(firstWorkerState, 0x3F80);
		Platform.Scheduler.Yield();
		CheckSchedulerState(firstWorkerState, 0x3F80);
		TestSchedulerMapping();
		thirdSchedulerThread = Scheduler.CreateThread(SchedulerThirdWorker);
		var completed = Scheduler.BeginSystemCall();
		if (!Scheduler.TryCompleteSystemCall(completed, schedulerResponse) ||
			Scheduler.WaitSystemCall(completed) != schedulerResponse)
		{
			Console.WriteLine("MOSA X64 ERROR: immediate system call failed");
			Debug.Fatal();
		}
		schedulerRequest = Scheduler.BeginSystemCall();
		Interlocked.Exchange(ref schedulerRequestPublished, 1);
		if (Scheduler.WaitSystemCall(schedulerRequest) != schedulerResponse)
		{
			Console.WriteLine("MOSA X64 ERROR: blocked system call failed");
			Debug.Fatal();
		}
		CheckSchedulerState(firstWorkerState, 0x3F80);
		Interlocked.Exchange(ref firstWorkerResumed, 1);
	}

	private static void SchedulerSecondWorker()
	{
		if (Interlocked.CompareExchange(ref firstWorkerRunning, 0, 0) == 0 || Scheduler.ClockTicks < 2)
		{
			Console.WriteLine("MOSA X64 ERROR: scheduler did not preempt first worker");
			Debug.Fatal();
		}
		Mosa.Runtime.x64.ExtendedState.Restore(secondWorkerState.ToUInt64());
		Interlocked.Exchange(ref secondWorkerRunning, 1);
		while (Interlocked.CompareExchange(ref schedulerRequestPublished, 0, 0) == 0 ||
			!Scheduler.TryGetThread(firstSchedulerThread, out var waiting) || waiting.Status != ThreadStatus.Sleeping)
			Platform.Scheduler.Yield();
		if (!Scheduler.TryCompleteSystemCall(schedulerRequest, schedulerResponse) ||
			Scheduler.TryCompleteSystemCall(schedulerRequest, schedulerResponse))
		{
			Console.WriteLine("MOSA X64 ERROR: system call completion failed");
			Debug.Fatal();
		}
		while (Interlocked.CompareExchange(ref firstWorkerResumed, 0, 0) == 0 ||
			Interlocked.CompareExchange(ref thirdWorkerRan, 0, 0) == 0 ||
			!Scheduler.TryGetThread(firstSchedulerThread, out var first) || first.Status != ThreadStatus.Terminated ||
			!Scheduler.TryGetThread(thirdSchedulerThread, out var third) || third.Status != ThreadStatus.Terminated)
		{
			Platform.Scheduler.Yield();
			CheckSchedulerState(secondWorkerState, 0x5F80);
		}
		Console.WriteLine("MOSA X64 SCHEDULER PROBE OK");
		Debug.Fatal();
	}

	private static void SchedulerThirdWorker()
	{
		CheckSchedulerState(thirdWorkerState, 0x1F80);
		Interlocked.Exchange(ref thirdWorkerRan, 1);
	}

	private static void TestSchedulerMapping()
	{
		var physical = PageFrameAllocator.Allocate();
		var address = VirtualPageAllocator.ReservePage();
		if (physical.IsNull || address.IsNull)
		{
			Console.WriteLine("MOSA X64 ERROR: scheduler mapping allocation failed");
			Debug.Fatal();
		}
		var blocked = address + Page.Size;
		var blockedPage = blocked.ToUInt64() / Page.Size;
		if (Platform.PageTable.FindAvailableVirtualPage(blockedPage, 1, blockedPage + 1) != blockedPage)
		{
			Console.WriteLine("MOSA X64 ERROR: scheduler mapping probe range is occupied");
			Debug.Fatal();
		}
		PageTable.MapVirtualAddressToPhysical(address, physical);
		PageTable.MapVirtualAddressToPhysical(blocked, physical);
		address.Store32(0, 0x12345678);
		var occupied = Platform.PageTable.FindAvailableVirtualPage(blockedPage, 1, blockedPage + 1);
		var crossing = Platform.PageTable.FindAvailableVirtualPage(blockedPage - 1, 2, blockedPage + 1);
		var next = VirtualPageAllocator.ReservePage();
		var enabledState = Platform.Interrupt.SaveAndDisable();
		var valid = (enabledState & 0x200) != 0 && occupied == blockedPage + 1 && crossing == blockedPage + 1 &&
			next > blocked && address.Load32() == 0x12345678 &&
			blocked.Load32() == 0x12345678 && PageTable.GetPhysicalAddressFromVirtual(address) == physical &&
			PageTable.GetPhysicalAddressFromVirtual(blocked) == physical;
		PageTable.MapVirtualAddressToPhysical(address, Pointer.Zero, false);
		PageTable.MapVirtualAddressToPhysical(blocked, Pointer.Zero, false);
		var disabledState = Platform.Interrupt.SaveAndDisable();
		valid &= (disabledState & 0x200) == 0 && PageTable.GetPhysicalAddressFromVirtual(address).IsNull &&
			PageTable.GetPhysicalAddressFromVirtual(blocked).IsNull;
		PageFrameAllocator.Release(physical, 1);
		Platform.Interrupt.Restore(enabledState);
		if (!valid)
		{
			Console.WriteLine("MOSA X64 ERROR: scheduler mapping state mismatch");
			Debug.Fatal();
		}
	}

	private static void CheckSchedulerState(Pointer state, uint expectedMxcsr)
	{
		var expectedLow = expectedMxcsr == 0x3F80 ? 0x1122334455667788UL : expectedMxcsr == 0x5F80 ? 0xFEDCBA9876543210UL : 0UL;
		var expectedHigh = expectedMxcsr == 0x3F80 ? 0x99AABBCCDDEEFF00UL : expectedMxcsr == 0x5F80 ? 0x0123456789ABCDEFUL : 0UL;

		Mosa.Runtime.x64.ExtendedState.Save(state.ToUInt64());
		if (state.Load32(24) != expectedMxcsr || state.Load64(400) != expectedLow || state.Load64(408) != expectedHigh)
		{
			Console.WriteLine("MOSA X64 ERROR: scheduler extended state mismatch");
			Debug.Fatal();
		}
	}

	private static Pointer interruptReturnStack;
	private static Pointer interruptReturnState;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void TestInterruptReturn()
	{
		interruptReturnStack = BootPageAllocator.AllocatePages(4);
		interruptReturnState = BootPageAllocator.AllocatePage();
		var top = interruptReturnStack + 4 * Page.Size;
		var frame = top - 256;
		var extended = new Pointer((frame.ToUInt64() - 640) & ~63UL);

		for (var offset = 0u; offset < 576; offset += 8)
			extended.Store64(offset, 0UL);

		extended.Store16(0, 0x037F);
		extended.Store32(24, 0x3F80);
		extended.Store64(512, 3UL);
		frame.Store64(136, Intrinsic.GetDelegateMethodAddress(new Action(InterruptReturnTarget)).ToUInt64());
		frame.Store64(144, Mosa.Runtime.x64.Native.GetCS());
		frame.Store64(152, 2UL);
		frame.Store64(160, (top - 8).ToUInt64());
		frame.Store64(168, Mosa.Runtime.x64.Native.GetSS());
		Console.WriteLine("MOSA X64 INTERRUPT RETURN PROBE START");
		Mosa.Runtime.x64.Native.InterruptReturn(frame.ToUInt64());
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void InterruptReturnTarget()
	{
		var stackFrame = Intrinsic.GetStackFrame();
		Mosa.Runtime.x64.ExtendedState.Save(interruptReturnState.ToUInt64());
		if ((Platform.Interrupt.SaveAndDisable() & 0x200) != 0 || stackFrame < interruptReturnStack ||
			stackFrame >= interruptReturnStack + 4 * Page.Size || interruptReturnState.Load32(24) != 0x3F80)
		{
			Console.WriteLine("MOSA X64 ERROR: interrupt return state mismatch");
			Debug.Fatal();
		}
		Console.WriteLine("MOSA X64 INTERRUPT RETURN PROBE OK");
		Debug.Fatal();
	}

	private static int counter = 0;

	public static void ProcessInterrupt(uint interrupt, uint errorCode)
	{
		Interlocked.Increment(ref counter);

		lock (spinlock)
		{
			Console.SetCursorPosition(0, 23);
			Console.Write("Counter: " + counter + " IRQ: " + interrupt + " Code: " + errorCode);
		}
	}

	private static void StartThreading()
	{
		Debug.WriteLine("Boot::StartThreadTest()");

		Scheduler.CreateThread(Program.EntryPoint);

		Scheduler.CreateThread(Thread1);
		Scheduler.CreateThread(Thread2);
		Scheduler.CreateThread(Thread3);
		Scheduler.CreateThread(Thread4);
		Scheduler.CreateThread(Thread5);

		Scheduler.Start();

		Debug.WriteLine("Boot::StartThreadTest() [Exit]");
	}

	private static readonly object spinlock = new();
	private static int totalticks = 0;

	private static void UpdateThreadTicks(int thread, uint ticks)
	{
		Interlocked.Increment(ref totalticks);

		if (totalticks % 10000 == 0)
		{
			lock (spinlock)
			{
				Console.SetCursorPosition(0, 1 + thread);
				Console.Write("Thread #" + thread + ": " + ticks);
			}
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void Thread1()
	{
		var ticks = 0u;

		while (true)
		{
			UpdateThreadTicks(1, ++ticks);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void Thread2()
	{
		var ticks = 0u;

		while (true)
		{
			UpdateThreadTicks(2, ++ticks);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void Thread3()
	{
		var ticks = 0u;

		while (true)
		{
			UpdateThreadTicks(3, ++ticks);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void Thread4()
	{
		var ticks = 0u;

		while (true)
		{
			UpdateThreadTicks(4, ++ticks);
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void Thread5()
	{
		var ticks = 0u;

		while (true)
		{
			UpdateThreadTicks(5, ++ticks);
		}
	}

	public static void ForceInclude()
	{
		Mosa.Kernel.BareMetal.x64.PlatformPlug.ForceInclude();
	}
}
