// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class InterruptQueue
{
	private const int MaxIRQs = 8196;

	private static int[] slots;
	private static int first;
	private static int last;
	private static int length;
	private static int queueLock;

	public static void Setup()
	{
		Debug.WriteLine("InterruptQueue:Setup()");

		slots = new int[8196];
		first = -1;
		last = -1;
		length = 0;

		for (var i = 0; i < MaxIRQs; i++)
		{
			slots[i] = -1;
		}

		Debug.WriteLine("InterruptQueue:Setup() [Exit]");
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
			Debug.WriteLine("InterruptQueue: invalid interrupt number");
			Debug.Fatal();
		}

		var state = Lock();
		try
		{
			if (last == -1)
			{
				first = (int)irq;
				last = (int)irq;
				length = 1;
			}
			else if (last != irq && slots[irq] == -1)
			{
				slots[last] = (int)irq;
				last = (int)irq;
				length++;
			}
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
			if (first == -1)
				return -1;

			var ret = first;
			first = slots[ret];
			slots[ret] = -1;
			if (first == -1)
				last = -1;
			length--;
			return ret;
		}
		finally
		{
			Unlock(state);
		}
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
