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

		Console.BackgroundColor = ConsoleColor.Blue;
		Console.ForegroundColor = ConsoleColor.White;
		Console.Clear();
		Console.WriteLine("Mosa.BareMetal.TextWorld.x64");
		Console.WriteLine();

		BootOptions.SetupStaticOptions();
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
				if (BootOptions.IsValue("x64-ap-interrupt-test", "1"))
					Console.WriteLine("MOSA X64 AP INTERRUPT PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ManagedProbeCount);
				if (BootOptions.IsValue("x64-ap-mtrr-test", "1"))
					Console.WriteLine("MOSA X64 AP MTRR PROBES: " + Mosa.Kernel.BareMetal.x64.LimineSecondaryProcessors.ManagedProbeCount);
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
			Debug.IsEnabled = debugEnabled;
			BootSettings.EnableDebugOutput = debugOutput;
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

		Division.DivisionBy7(254u);

		//InterruptManager.SetHandler(ProcessInterrupt);

		//StartThreading();

		// Will never get here!
		//Debug.WriteLine("ERROR: Thread Start Failure");

		Debug.WriteLine("ERROR: Done!");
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
