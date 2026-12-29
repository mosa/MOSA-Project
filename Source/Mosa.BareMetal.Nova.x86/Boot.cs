// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.x86;

public static class Boot
{
	private static int[] validationWorkers;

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

			for (var slot = 1; slot < validationWorkers.Length; slot++)
				Scheduler.CreateThreadOnProcessor(ValidationWorker, slot, "SMP validation worker");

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

	private static void ValidateProcessors()
	{
		var slots = validationWorkers.Length;
		var started = Scheduler.StartedProcessorCount;

		if (ProcessorInformation.TopologySlotCount != slots)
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
			while (Interlocked.CompareExchange(ref validationWorkers[slot], 0, 0) == 0)
				Platform.Scheduler.Yield();

			Debug.WriteLine("x86.scheduler.worker slot=" + slot);
		}

		Debug.WriteLine("##PASS##");
	}

	public static void ForceInclude()
	{
		Mosa.Kernel.BareMetal.x86.PlatformPlug.ForceInclude();
	}
}
