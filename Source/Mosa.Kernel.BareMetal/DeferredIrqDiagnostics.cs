// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class DeferredIrqDiagnostics
{
	private const int FirstDeviceVector = 32;
	private const int DeviceVectorCount = 213;
	private static int[] depth;
	private static int[] allocations;
	private static int[] received;
	private static int[] dispatched;
	private static int[] picDelivered;
	private static int[] picMasterEoi;
	private static int[] picSlaveEoi;
	private static int[] picSequence;
	private static int[] ioApicDelivered;
	private static int[] ioApicClaimed;
	private static int[] ioApicUnclaimed;
	private static int[] ioApicEoi;
	private static int[] ioApicSequence;
	private static int[] spurious;
	private static int totalIoApicUnclaimed;
	private static int totalSpurious;
	private static byte[] allocationTest;

	public static bool Enabled => depth != null;

	public static uint TotalIoApicUnclaimed => unchecked((uint)Interlocked.CompareExchange(ref totalIoApicUnclaimed, 0, 0));

	public static uint TotalSpurious => unchecked((uint)Interlocked.CompareExchange(ref totalSpurious, 0, 0));

	public static void Initialize(int processors)
	{
		if (processors <= 0 || depth != null)
			Debug.Fatal();

		allocations = new int[processors];
		received = new int[8196];
		dispatched = new int[8196];
		picDelivered = new int[processors * 16];
		picMasterEoi = new int[processors * 16];
		picSlaveEoi = new int[processors * 16];
		picSequence = new int[processors];
		ioApicDelivered = new int[processors * DeviceVectorCount];
		ioApicClaimed = new int[processors * DeviceVectorCount];
		ioApicUnclaimed = new int[processors * DeviceVectorCount];
		ioApicEoi = new int[processors * DeviceVectorCount];
		ioApicSequence = new int[processors];
		spurious = new int[processors];
		depth = new int[processors];
	}

	public static bool VerifyAllocationCounter()
	{
		var slot = Enter(0);
		allocationTest = new byte[16];
		Exit(slot);
		var observed = allocations[slot];
		allocations[slot] = 0;
		received[0] = 0;
		return allocationTest.Length == 16 && observed == 1;
	}

	internal static int Enter(uint vector)
	{
		var slot = Platform.Scheduler.GetProcessorIndex();
		if (slot < 0 || slot >= depth.Length || vector >= received.Length)
			Debug.Fatal();

		Interlocked.Increment(ref depth[slot]);
		Interlocked.Increment(ref received[vector]);
		return slot;
	}

	internal static void Exit(int slot) => Interlocked.Decrement(ref depth[slot]);

	internal static void RecordAllocation()
	{
		if (!Enabled)
			return;

		var slot = Platform.Scheduler.GetProcessorIndex();
		if (slot < 0 || slot >= depth.Length)
			Debug.Fatal();

		if (Interlocked.CompareExchange(ref depth[slot], 0, 0) != 0)
			Interlocked.Increment(ref allocations[slot]);
	}

	internal static void RecordDispatch(uint vector)
	{
		if (Enabled && vector < dispatched.Length)
			Interlocked.Increment(ref dispatched[vector]);
	}

	public static void RecordPicDelivery(uint vector)
	{
		if (!Enabled)
			return;

		var index = GetPicIndex(vector);
		Interlocked.Increment(ref picSequence[index / 16]);
		Interlocked.Increment(ref picDelivered[index]);
	}

	public static void RecordPicFinish(uint vector)
	{
		if (Enabled)
			Interlocked.Increment(ref picSequence[GetPicIndex(vector) / 16]);
	}

	public static void RecordPicEoi(uint vector, bool slave)
	{
		if (!Enabled || vector < 32 || vector >= 48)
			return;

		var index = GetPicIndex(vector);
		if (slave)
			Interlocked.Increment(ref picSlaveEoi[index]);
		else
			Interlocked.Increment(ref picMasterEoi[index]);
	}

	public static void RecordIoApicDelivery(uint vector)
	{
		if (!Enabled)
			return;

		var index = GetIoApicIndex(vector);
		Interlocked.Increment(ref ioApicSequence[index / DeviceVectorCount]);
		Interlocked.Increment(ref ioApicDelivered[index]);
	}

	public static void RecordIoApicClaim(uint vector, bool claimed)
	{
		if (!claimed)
			Interlocked.Increment(ref totalIoApicUnclaimed);

		if (!Enabled)
			return;

		var index = GetIoApicIndex(vector);
		if (claimed)
			Interlocked.Increment(ref ioApicClaimed[index]);
		else
			Interlocked.Increment(ref ioApicUnclaimed[index]);
	}

	public static void RecordIoApicEoi(uint vector)
	{
		if (Enabled)
			Interlocked.Increment(ref ioApicEoi[GetIoApicIndex(vector)]);
	}

	public static void RecordIoApicFinish(uint vector)
	{
		if (Enabled)
			Interlocked.Increment(ref ioApicSequence[GetIoApicIndex(vector) / DeviceVectorCount]);
	}

	public static void RecordSpurious()
	{
		Interlocked.Increment(ref totalSpurious);
		if (!Enabled)
			return;

		var slot = Platform.Scheduler.GetProcessorIndex();
		if (slot < 0 || slot >= spurious.Length)
			Debug.Fatal();

		Interlocked.Increment(ref spurious[slot]);
	}

	private static int GetPicIndex(uint vector)
	{
		var slot = Platform.Scheduler.GetProcessorIndex();
		if (slot < 0 || slot >= depth.Length)
			Debug.Fatal();

		return slot * 16 + (int)vector - 32;
	}

	private static int GetIoApicIndex(uint vector)
	{
		var slot = Platform.Scheduler.GetProcessorIndex();
		if (slot < 0 || slot >= depth.Length || vector < FirstDeviceVector || vector >= FirstDeviceVector + DeviceVectorCount)
			Debug.Fatal();

		return slot * DeviceVectorCount + (int)vector - FirstDeviceVector;
	}

	public static bool RunSyntheticStorm(out int queued, out int allocationDelta)
	{
		queued = -1;
		allocationDelta = -1;
		var state = Platform.Interrupt.SaveAndDisable();
		try
		{
			if (!Enabled || InterruptQueue.GetLength() != 0)
				return false;

			var slot = Platform.Scheduler.GetProcessorIndex();
			if (slot != 0)
				Debug.Fatal();

			var before = GetAllocations(slot);
			for (var round = 0; round < 4096; round++)
			{
				InterruptManager.ProcessInterrupt(251, 0);
				InterruptManager.ProcessInterrupt(252, 0);
				InterruptManager.ProcessInterrupt(253, 0);
			}

			queued = InterruptQueue.GetLength();
			allocationDelta = GetAllocations(slot) - before;
			return queued == 3 && allocationDelta == 0;
		}
		finally
		{
			Platform.Interrupt.Restore(state);
		}
	}

	public static int GetAllocations(int slot) => Interlocked.CompareExchange(ref allocations[slot], 0, 0);

	public static int GetReceived(int vector) => Interlocked.CompareExchange(ref received[vector], 0, 0);

	public static int GetDispatched(int vector) => Interlocked.CompareExchange(ref dispatched[vector], 0, 0);

	public static int GetSpurious(int slot) => Interlocked.CompareExchange(ref spurious[slot], 0, 0);

	public static bool TryGetIoApicSnapshot(int slot, int vector, out int delivered, out int claimed, out int unclaimed, out int eoi)
	{
		delivered = claimed = unclaimed = eoi = 0;
		if (!Enabled || slot < 0 || slot >= ioApicSequence.Length || vector < FirstDeviceVector || vector >= FirstDeviceVector + DeviceVectorCount)
			return false;

		var index = slot * DeviceVectorCount + vector - FirstDeviceVector;
		for (var attempt = 0; attempt < 100000; attempt++)
		{
			var before = Interlocked.CompareExchange(ref ioApicSequence[slot], 0, 0);
			if ((before & 1) != 0)
				continue;

			delivered = Interlocked.CompareExchange(ref ioApicDelivered[index], 0, 0);
			claimed = Interlocked.CompareExchange(ref ioApicClaimed[index], 0, 0);
			unclaimed = Interlocked.CompareExchange(ref ioApicUnclaimed[index], 0, 0);
			eoi = Interlocked.CompareExchange(ref ioApicEoi[index], 0, 0);
			if (before == Interlocked.CompareExchange(ref ioApicSequence[slot], 0, 0))
				return true;
		}

		return false;
	}

	public static bool TryGetPicSnapshot(int slot, int vector, out int delivered, out int masterEoi, out int slaveEoi)
	{
		var index = slot * 16 + vector - 32;
		delivered = masterEoi = slaveEoi = 0;
		for (var attempt = 0; attempt < 100000; attempt++)
		{
			var before = Interlocked.CompareExchange(ref picSequence[slot], 0, 0);
			if ((before & 1) != 0)
				continue;

			delivered = Interlocked.CompareExchange(ref picDelivered[index], 0, 0);
			masterEoi = Interlocked.CompareExchange(ref picMasterEoi[index], 0, 0);
			slaveEoi = Interlocked.CompareExchange(ref picSlaveEoi[index], 0, 0);
			if (before == Interlocked.CompareExchange(ref picSequence[slot], 0, 0))
				return true;
		}

		return false;
	}
}
