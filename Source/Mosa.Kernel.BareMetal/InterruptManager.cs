// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

public delegate void InterruptHandler(uint irq, uint error);

public static class InterruptManager
{
	private static InterruptHandler deferredHandler;
	private static uint deferredWorkerIndex;

	public static void Initialize()
	{
		Debug.WriteLineM1("D", "interrupt", "manager.setup.begin");

		deferredHandler = null;
		deferredWorkerIndex = 0;
		InterruptQueue.Initialize();
		Platform.Interrupt.Initialize();

		Debug.WriteLineM1("I", "interrupt", "manager.setup.complete");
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
			Debug.WriteLineM1("E", "interrupt", "worker.already_started");
			Debug.Fatal();
		}

		deferredWorkerIndex = Scheduler.CreateThreadOnProcessor(DeferredInterruptWorker, 0, "IRQ deferred worker");
		InterruptQueue.SetWorker(WakeDeferredWorker, SleepDeferredWorker);
	}

	[Mosa.Runtime.NoSafePoint]
	public static void ProcessInterrupt(uint interrupt, uint errorCode)
	{
		if (!DeferredIrqDiagnostics.Enabled)
		{
			InterruptQueue.EnqueueCoalesced(interrupt);
			return;
		}

		var slot = DeferredIrqDiagnostics.Enter(interrupt);
		try
		{
			InterruptQueue.EnqueueCoalesced(interrupt);
		}
		finally
		{
			DeferredIrqDiagnostics.Exit(slot);
		}
	}

	internal static void DispatchDeferredInterrupt(uint interrupt)
	{
		DeferredIrqDiagnostics.RecordDispatch(interrupt);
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
