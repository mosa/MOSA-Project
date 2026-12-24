// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

public delegate void InterruptHandler(uint irq, uint error);

public static class InterruptManager
{
	private static InterruptHandler deferredHandler;
	private static uint deferredWorkerIndex;

	public static void Initialize()
	{
		Debug.WriteLine("InterreuptManager:Setup()");

		deferredHandler = null;
		deferredWorkerIndex = 0;
		InterruptQueue.Initialize();
		Platform.Interrupt.Initialize();

		Debug.WriteLine("InterreuptManager:Setup() [Exit]");
	}

	public static void SetHandler(InterruptHandler handler)
	{
		Platform.Interrupt.SetHandler(handler);
	}

	public static void SetDeferredHandler(InterruptHandler handler)
	{
		deferredHandler = handler;
	}

	public static void StartDeferredWorker()
	{
		if (deferredWorkerIndex != 0)
		{
			Debug.WriteLine("InterruptManager: deferred worker already started");
			Debug.Fatal();
		}

		deferredWorkerIndex = Scheduler.CreateThreadOnProcessor(DeferredInterruptWorker, 0, "IRQ deferred worker");
		InterruptQueue.SetWorker(WakeDeferredWorker, SleepDeferredWorker);
	}

	[Mosa.Runtime.NoSafePoint]
	public static void ProcessInterrupt(uint interrupt, uint errorCode)
	{
		InterruptQueue.EnqueueCoalesced(interrupt);
	}

	internal static void DispatchDeferredInterrupt(uint interrupt)
	{
		deferredHandler?.Invoke(interrupt, 0);
	}

	[Mosa.Runtime.NoSafePoint]
	private static void WakeDeferredWorker() => Scheduler.WakeThread(deferredWorkerIndex);

	[Mosa.Runtime.NoSafePoint]
	private static void SleepDeferredWorker() => Scheduler.SleepCurrentThread();

	private static void DeferredInterruptWorker()
	{
		while (true)
		{
			var interrupt = InterruptQueue.DequeueOrSleepWorker();
			if (interrupt < 0)
			{
				Platform.Scheduler.Yield();
				continue;
			}

			DispatchDeferredInterrupt((uint)interrupt);
		}
	}
}
