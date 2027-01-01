// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Kernel.BareMetal.x86;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.x86;
using Mosa.UnitTests.Optimization;

namespace Mosa.UnitTests.BareMetal.x86;

public static class Boot
{
	private static int signalReceived;
	private static Pointer signalFaultPage;
	private static uint signalInitialValue;
	private static int pollWorkerRunning;
	private static int pollWorkerRelease;
	private static int pollWorkerFinished;
	private static int boundaryValue;

	[Plug("Mosa.Runtime.StartUp::BootOptions")]
	public static void SetBootOptions()
	{
		BootSettings.EnableDebugOutput = false;
	}

	public static void Main()
	{
		Mosa.Kernel.BareMetal.Scheduler.CreateThread(RunTests);
		Mosa.Kernel.BareMetal.Scheduler.Start();
	}

	private static void RunTests()
	{
		if (!VirtualPageAllocator.GetPhysicalAddress(new Pointer(1)).IsNull ||
			VirtualPageAllocator.GetPhysicalAddress(new Pointer(Page.Size)) != new Pointer(Page.Size))
		{
			Debug.WriteLine("Invalid null page or GC poll page mapping");
			Debug.Fatal();
		}
		VerifyNullPageBoundary();

		signalFaultPage = VirtualPageAllocator.ReservePage();
		if (!VirtualPageAllocator.GetPhysicalAddress(signalFaultPage).IsNull)
		{
			Debug.WriteLine("Interrupt fault test page was already mapped");
			Debug.Fatal();
		}

		IDT.SetInterruptHandler(VerifySignal);
		var interruptState = Platform.Interrupt.SaveAndDisable();
		var queuedBefore = InterruptQueue.GetLength();
		Native.Int(InterruptVector.UnitTestSignal);
		var queuedAfter = InterruptQueue.GetLength();
		Platform.Interrupt.Restore(interruptState);
		if (Interlocked.CompareExchange(ref signalReceived, 0, 0) == 0)
		{
			Debug.WriteLine("Unit test software interrupt was not dispatched");
			Debug.Fatal();
		}
		if (queuedAfter != queuedBefore)
		{
			Debug.WriteLine("Unit test software interrupt was queued as a hardware interrupt");
			Debug.Fatal();
		}
		if (signalInitialValue != 0 || VirtualPageAllocator.GetPhysicalAddress(signalFaultPage).IsNull || signalFaultPage.Load32(0) != 0x12345678)
		{
			Debug.WriteLine("Nested interrupt demand fault failed");
			Debug.Fatal();
		}

		VerifyDemandPageFaults();
		VerifySchedulerStackMappings();
		if (Mosa.Kernel.BareMetal.Scheduler.ProcessorSlotCount == 1)
			VerifyGCPollFault();
		IDT.SetInterruptHandler(ProcessInterrupt);
		UnitTestEngine.Setup(SerialController.COM1);
		UnitTestEngine.EnterTestReadyLoop();
	}

	private static void VerifyNullPageBoundary()
	{
		var caught = false;
		try
		{
			Interlocked.Exchange(ref boundaryValue, new Pointer(Page.Size - 1).Load8());
		}
		catch (System.NullReferenceException)
		{
			caught = true;
		}

		if (!caught || !VirtualPageAllocator.GetPhysicalAddress(new Pointer(1)).IsNull)
		{
			Debug.WriteLine("Null page boundary fault failed");
			Debug.Fatal();
		}
	}

	[NoSafePoint]
	private static void VerifyGCPollFault()
	{
		Mosa.Kernel.BareMetal.Scheduler.CreateThread(PollWorker);
		for (var attempt = 0; Interlocked.CompareExchange(ref pollWorkerRunning, 0, 0) == 0; attempt++)
		{
			if (attempt == 10000)
				Debug.Fatal();
			Mosa.Kernel.BareMetal.x86.Scheduler.Yield();
		}

		if (!Mosa.Kernel.BareMetal.GC.GCSafePoint.RequestStop())
			Debug.Fatal();
		for (var attempt = 0; Mosa.Kernel.BareMetal.GC.GCSafePoint.ParkedCount == 0; attempt++)
		{
			if (attempt == 10000)
				Debug.Fatal();
			Mosa.Kernel.BareMetal.x86.Scheduler.Yield();
		}

		Interlocked.Exchange(ref pollWorkerRelease, 1);
		if (!Mosa.Kernel.BareMetal.GC.GCSafePoint.Release())
			Debug.Fatal();
		for (var attempt = 0; Interlocked.CompareExchange(ref pollWorkerFinished, 0, 0) == 0; attempt++)
		{
			if (attempt == 10000)
				Debug.Fatal();
			Mosa.Kernel.BareMetal.x86.Scheduler.Yield();
		}

		if (Mosa.Kernel.BareMetal.GC.GCSafePoint.ParkedCount != 0 ||
			VirtualPageAllocator.GetPhysicalAddress(new Pointer(Page.Size)) != new Pointer(Page.Size))
			Debug.Fatal();
	}

	private static void PollWorker()
	{
		Interlocked.Exchange(ref pollWorkerRunning, 1);
		while (Interlocked.CompareExchange(ref pollWorkerRelease, 0, 0) == 0)
			Native.Pause();
		Interlocked.Exchange(ref pollWorkerFinished, 1);
	}

	private static void VerifySchedulerStackMappings()
	{
		var verifiedWorker = false;
		var verifiedIdle = false;
		for (var index = 0u; index < Mosa.Kernel.BareMetal.Scheduler.ThreadSlotCount; index++)
		{
			if (!Mosa.Kernel.BareMetal.Scheduler.TryGetThread(index, out var thread) || thread.StackBottom.IsNull)
				continue;

			if (thread.StackTop <= thread.StackBottom)
			{
				Debug.WriteLine("Scheduler stack has invalid bounds");
				Debug.Fatal();
			}
			for (var page = thread.StackBottom; page < thread.StackTop; page += Page.Size)
			{
				if (VirtualPageAllocator.GetPhysicalAddress(page).IsNull)
				{
					Debug.WriteLine("Scheduler stack page is not mapped");
					Debug.Fatal();
				}
			}

			verifiedIdle |= thread.Name == "Idle";
			verifiedWorker |= thread.Name == "IRQ deferred worker";
		}
		if (!verifiedIdle || !verifiedWorker)
		{
			Debug.WriteLine("Expected scheduler stacks were not verified");
			Debug.Fatal();
		}
	}

	private static void VerifyDemandPageFaults()
	{
		var start = VirtualPageAllocator.ReservePages(2);
		for (var index = 0u; index < 2; index++)
		{
			var page = start + index * Page.Size;
			if (!VirtualPageAllocator.GetPhysicalAddress(page).IsNull)
			{
				Debug.WriteLine("Demand page was already mapped");
				Debug.Fatal();
			}

			var state = index == 1 ? Platform.Interrupt.SaveAndDisable() : 0u;
			try
			{
				for (var offset = 0u; offset < Page.Size; offset += sizeof(uint))
				{
					if (page.Load32(offset) != 0)
					{
						Debug.WriteLine("Demand page was not cleared");
						Debug.Fatal();
					}
				}
			}
			finally
			{
				if (index == 1)
					Platform.Interrupt.Restore(state);
			}

			if (VirtualPageAllocator.GetPhysicalAddress(page).IsNull)
			{
				Debug.WriteLine("Demand page was not mapped");
				Debug.Fatal();
			}
			page.Store32(0, index + 1);
		}

		if (start.Load32(0) != 1 || (start + Page.Size).Load32(0) != 2)
		{
			Debug.WriteLine("Demand pages do not retain independent contents");
			Debug.Fatal();
		}
	}

	[NoSafePoint]
	private static void VerifySignal(uint interrupt, uint errorCode)
	{
		if (interrupt == InterruptVector.UnitTestSignal)
		{
			signalInitialValue = signalFaultPage.Load32(0);
			signalFaultPage.Store32(0, 0x12345678);
			Interlocked.Exchange(ref signalReceived, 1);
		}
	}

	private static void ProcessInterrupt(uint interrupt, uint errorCode) => UnitTestEngine.Process();

	private static void ForceLoad()
	{
		Division.DivisionBy7(1);
	}
}
