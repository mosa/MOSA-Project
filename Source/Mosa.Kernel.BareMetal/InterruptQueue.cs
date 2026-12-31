// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class InterruptQueue
{
	private const int MaxIRQs = 8196;

	private static int[] slots;
	private static bool[] pending;
	private static int first;
	private static int last;
	private static int length;
	private static int queueLock;
	private static System.Action wakeWorker;
	private static System.Action sleepWorker;

	public static void Initialize()
	{
		Debug.WriteLineM1("D", "interrupt", "queue.setup.begin");

		slots = new int[MaxIRQs];
		pending = new bool[MaxIRQs];
		first = 0;
		last = 0;
		length = 0;
		queueLock = 0;
		wakeWorker = null;
		sleepWorker = null;

		Debug.WriteLineM1("I", "interrupt", "queue.setup.complete");
	}

	public static int GetLength()
	{
		var state = Lock();
		try
		{
			return length;
		}
		finally
		{
			Unlock(state);
		}
	}

	public static void Enqueue(uint irq)
	{
		if (irq >= MaxIRQs)
		{
			Debug.WriteLineM1("E", "interrupt", "queue.irq_invalid");
			Debug.Fatal();
		}

		var state = Lock();
		try
		{
			if (length == slots.Length)
			{
				Debug.WriteLineM1("E", "interrupt", "queue.capacity_exceeded");
				Debug.Fatal();
			}

			var wasEmpty = length == 0;
			slots[last] = (int)irq;
			last = (last + 1) % slots.Length;
			length++;
			if (wasEmpty)
				wakeWorker?.Invoke();
		}
		finally
		{
			Unlock(state);
		}
	}

	internal static void EnqueueCoalesced(uint irq)
	{
		if (irq >= MaxIRQs)
		{
			Debug.WriteLineM1("E", "interrupt", "queue.irq_invalid");
			Debug.Fatal();
		}

		var state = Lock();
		try
		{
			if (pending[irq])
				return;
			if (length == slots.Length)
			{
				Debug.WriteLineM1("E", "interrupt", "queue.capacity_exceeded");
				Debug.Fatal();
			}

			var wasEmpty = length == 0;
			pending[irq] = true;
			slots[last] = ~(int)irq;
			last = (last + 1) % slots.Length;
			length++;
			if (wasEmpty)
				wakeWorker?.Invoke();
		}
		finally
		{
			Unlock(state);
		}
	}

	internal static void SetWorker(System.Action wake, System.Action sleep)
	{
		wakeWorker = wake;
		sleepWorker = sleep;
	}

	internal static bool TryRemoveCoalescedTailPair(uint firstIrq, uint secondIrq, int precedingCount)
	{
		if (firstIrq >= MaxIRQs || secondIrq >= MaxIRQs || firstIrq == secondIrq || precedingCount < 0)
			return false;

		var state = Lock();
		try
		{
			if (length < 2 || length - 2 != precedingCount)
				return false;

			var second = (last + slots.Length - 1) % slots.Length;
			var first = (second + slots.Length - 1) % slots.Length;
			if (slots[first] != ~(int)firstIrq || slots[second] != ~(int)secondIrq)
				return false;

			last = first;
			length -= 2;
			pending[firstIrq] = false;
			pending[secondIrq] = false;
			return true;
		}
		finally
		{
			Unlock(state);
		}
	}

	public static int Dequeue()
	{
		var state = Lock();
		try
		{
			return DequeueLocked();
		}
		finally
		{
			Unlock(state);
		}
	}

	internal static int DequeueOrSleepWorker()
	{
		var state = Lock();
		try
		{
			if (length == 0)
			{
				sleepWorker?.Invoke();
				return -1;
			}

			return DequeueLocked();
		}
		finally
		{
			Unlock(state);
		}
	}

	private static int DequeueLocked()
	{
		if (length == 0)
			return -1;

		var ret = slots[first];
		first = (first + 1) % slots.Length;
		length--;
		if (ret < 0)
		{
			ret = ~ret;
			pending[ret] = false;
		}
		return ret;
	}

	private static uint Lock()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		while (Interlocked.CompareExchange(ref queueLock, 1, 0) != 0)
			Platform.Interrupt.ServicePendingShootdown();
		return state;
	}

	private static void Unlock(uint state)
	{
		Interlocked.Exchange(ref queueLock, 0);
		Platform.Interrupt.Restore(state);
	}
}
