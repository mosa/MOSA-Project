// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;

namespace Mosa.BareMetal.Nova.x86;

public static class Boot
{
	private static int[] validationWorkers;
	private static int unpinnedWorkers;
	private static uint beforePinnedThread;
	private static int beforePinnedProcessor = -1;
	private static int afterPinnedProcessor = -1;
	private static int recyclablePinnedProcessor = -1;

	private static bool IsRevocationProbe => BootOptions.IsValue("x86-ap-before-registration-test", "1") || BootOptions.IsValue("x86-ap-after-registration-test", "1");

	public static void Main()
	{
		Debug.WriteLineM1("I", "boot", "kernel.entry", "arch", "x86");

		if (BootOptions.IsValue("scheduler-lock-stress-test", "1"))
		{
			SchedulerLockStressProbe.Prepare();
			Scheduler.Start();
			Debug.Fatal();
		}

		if (BootOptions.IsValue("scheduler-placement-test", "1"))
		{
			SchedulerPlacementProbe.Prepare();
			Scheduler.Start();
			Debug.Fatal();
		}

		if (BootOptions.IsValue("x86-smp-validation", "1"))
		{
			validationWorkers = new int[Scheduler.ProcessorSlotCount];
			var revokedProbe = IsRevocationProbe;

			for (var slot = 1; slot < validationWorkers.Length; slot++)
			{
				if (!revokedProbe || slot != 1)
					Scheduler.CreateThreadOnProcessor(ValidationWorker, slot, "SMP validation worker");
			}

			if (revokedProbe)
			{
				for (var slot = 0; slot < validationWorkers.Length; slot++)
					Scheduler.CreateThread(UnpinnedWorker);
				beforePinnedThread = Scheduler.CreateThreadOnProcessor(BeforePinnedWorker, 1, "before revocation");
				if (BootOptions.IsValue("x86-ap-worker-before-revocation-test", "1") &&
					Scheduler.CreateProcessorWorkerOnProcessor(UnexpectedWorker, 1, "early-worker") == null)
					Debug.Fatal();
			}

			Scheduler.CreateThreadOnProcessor(ValidateProcessors, 0, "SMP validation");
			Scheduler.Start();
			Debug.Fatal();
		}

		var windows = Program.UseWindowsDesktop();
		var consoleMode = Program.UseConsole();
		if (windows)
			Program.ShowDesktopStartup();

		var threadName = windows ? "Nova Desktop" : consoleMode ? "Nova Console" : "Nova Startup";
		Scheduler.CreateThread(Program.EntryPoint, threadName, windows ? SchedulerPriority.High : SchedulerPriority.Medium);
		Scheduler.Start();
		Debug.WriteLineM1("E", "scheduler", "stopped", "arch", "x86");
		Debug.Fatal();
	}

	private static void ValidationWorker()
	{
		var slot = Platform.Scheduler.GetProcessorIndex();

		if (slot <= 0 || slot >= validationWorkers.Length)
			Debug.Fatal();

		Interlocked.Exchange(ref validationWorkers[slot], 1);
	}

	private static void UnpinnedWorker() => Interlocked.Increment(ref unpinnedWorkers);
	private static void BeforePinnedWorker() => Interlocked.Exchange(ref beforePinnedProcessor, Platform.Scheduler.GetProcessorIndex());
	private static void AfterPinnedWorker() => Interlocked.Exchange(ref afterPinnedProcessor, Platform.Scheduler.GetProcessorIndex());
	private static void RecyclablePinnedWorker() => Interlocked.Exchange(ref recyclablePinnedProcessor, Platform.Scheduler.GetProcessorIndex());
	private static void UnexpectedWorker() => Debug.Fatal();

	private static void ValidateProcessors()
	{
		var slots = validationWorkers.Length;
		var started = Scheduler.StartedProcessorCount;
		var revokedProbe = IsRevocationProbe;

		if (ProcessorInformation.TopologySlotCount != slots || started != slots - (revokedProbe ? 1 : 0))
			Debug.Fatal();

		for (var slot = 0; slot < slots; slot++)
		{
			var processor = ProcessorInformation.GetTopology(slot);

			Debug.WriteLine("topology.slot slot=" + slot + " apic_id=" + processor.ApicId + " package=" + processor.PackageId +
				" core=" + processor.CoreId + " sibling=" + processor.SiblingIndex + " group=" + processor.SiblingGroup +
				" rank=" + processor.PlacementRank + " type=" + processor.CoreType + " l1d=" + processor.L1DataCacheBytes +
				" l1i=" + processor.L1InstructionCacheBytes + " l2=" + processor.L2CacheBytes);
		}

		Debug.WriteLine("x86.topology.started slots=" + slots + " started=" + started);
		Debug.WriteLine("x86.scheduler.running slot=0");

		for (var slot = 1; slot < slots; slot++)
		{
			if (revokedProbe && slot == 1)
				continue;

			while (Interlocked.CompareExchange(ref validationWorkers[slot], 0, 0) == 0)
				Platform.Scheduler.Yield();

			Debug.WriteLine("x86.scheduler.worker slot=" + slot);
		}

		if (revokedProbe)
		{
			var afterThread = Scheduler.CreateThreadOnProcessor(AfterPinnedWorker, 1, "after revocation");
			var recyclableThread = Scheduler.CreateRecyclableThreadOnProcessor(RecyclablePinnedWorker, 1, "recyclable after revocation");
			if (Scheduler.CreateProcessorWorkerOnProcessor(UnexpectedWorker, 1, "unexpected processor worker") != null)
				Debug.Fatal();
			Scheduler.TryGetThread(beforePinnedThread, out var beforeThread);
			Scheduler.TryGetThread(afterThread, out var redirectedThread);
			for (var attempt = 0u; attempt < 100000 && (Interlocked.CompareExchange(ref unpinnedWorkers, 0, 0) != slots ||
				beforeThread.Status != ThreadStatus.Terminated || redirectedThread.Status != ThreadStatus.Terminated || recyclableThread.Status != ThreadStatus.Terminated); attempt++)
				Platform.Scheduler.Yield();
			if (Interlocked.CompareExchange(ref unpinnedWorkers, 0, 0) != slots || beforeThread.Status != ThreadStatus.Terminated ||
				redirectedThread.Status != ThreadStatus.Terminated || recyclableThread.Status != ThreadStatus.Terminated ||
				Interlocked.CompareExchange(ref beforePinnedProcessor, 0, 0) != 0 || Interlocked.CompareExchange(ref afterPinnedProcessor, 0, 0) != 0 ||
				Interlocked.CompareExchange(ref recyclablePinnedProcessor, 0, 0) != 0)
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

			var iterations = 0;
			Scheduler.ParallelFor(0, 32, index => Interlocked.Increment(ref iterations));
			if (iterations != 32)
				Debug.Fatal();
			Debug.WriteLine("topology.parallel_workers_ok");
			Debug.WriteLine("topology.revoked_work_ok");
		}

		Debug.WriteLine("##PASS##");
	}

	public static void ForceInclude()
	{
		Mosa.Kernel.BareMetal.x86.PlatformPlug.ForceInclude();
	}
}
