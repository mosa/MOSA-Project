// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.GC;

/// <summary>
/// Cooperative stop-the-world support. A collector requests a stop by making the poll page inaccessible; every
/// thread that reaches a compiler-inserted safepoint then takes a page fault on the poll page and is parked here
/// until the collector releases the world.
/// </summary>
/// <remarks>
/// Everything in this class runs inside the page-fault handler and must never poll, allocate managed memory or take locks.
/// Unmapping/mapping the page only affects the current CPU's translations until multi-processor TLB shootdown exists.
/// </remarks>
[NoSafePoint]
[NoManagedAllocation]
public static class GCSafePoint
{
	private static int stopRequested;
	private static int parkedCount;

	/// <summary>
	/// True while a collector has requested that all threads stop at their next safepoint.
	/// </summary>
	public static bool IsStopRequested => Interlocked.CompareExchange(ref stopRequested, 0, 0) != 0;

	/// <summary>
	/// The number of threads currently parked at a safepoint.
	/// </summary>
	public static int ParkedCount => Interlocked.CompareExchange(ref parkedCount, 0, 0);

	/// <summary>
	/// Determines whether a faulting address belongs to the GC poll page.
	/// </summary>
	public static bool IsPollAddress(uint address) => address >= GCPollPage.Address && address < GCPollPage.Address + GCPollPage.Size;

	/// <summary>
	/// Requests that all threads stop at their next safepoint. Returns false if a stop is already in progress
	/// or the platform cannot unmap the poll page.
	/// </summary>
	public static bool RequestStop()
	{
		if (Interlocked.CompareExchange(ref stopRequested, 1, 0) != 0)
			return false;

		if (!GCPollPage.Unmap())
		{
			Interlocked.CompareExchange(ref stopRequested, 0, 1);
			return false;
		}

		return true;
	}

	/// <summary>
	/// Resumes all parked threads.
	/// </summary>
	public static void Release()
	{
		GCPollPage.Map();

		Interlocked.CompareExchange(ref stopRequested, 0, 1);
	}

	/// <summary>
	/// Waits for <paramref name="count"/> threads to be parked.
	/// </summary>
	public static void WaitForParked(int count)
	{
		while (ParkedCount < count)
		{
			Platform.Interrupt.Enable();
			Platform.Scheduler.Yield();
		}
	}

	/// <summary>
	/// Called from the page-fault handler when a thread faults on the poll page.
	/// Interrupts are enabled while waiting so the scheduler can run other threads, including the collector.
	/// </summary>
	public static void Park()
	{
		if (!IsStopRequested)
			return; // the world was already released; the poll instruction is simply retried

		Interlocked.Increment(ref parkedCount);

		while (IsStopRequested)
		{
			Platform.Interrupt.Enable();
			Platform.Scheduler.Yield();
		}

		Interlocked.Decrement(ref parkedCount);
	}
}
