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
	private const int Idle = 0;
	private const int Protecting = 1;
	private const int Stopping = 2;
	private const int Restoring = 3;

	private static int state;
	private static int parkedCount;

	/// <summary>
	/// True while a collector has requested that all threads stop at their next safepoint.
	/// </summary>
	public static bool IsStopRequested => Interlocked.CompareExchange(ref state, Idle, Idle) != Idle;

	/// <summary>
	/// The number of threads currently parked at a safepoint.
	/// </summary>
	public static int ParkedCount => Interlocked.CompareExchange(ref parkedCount, 0, 0);

	/// <summary>
	/// Determines whether a faulting address belongs to the GC poll page.
	/// </summary>
	public static bool IsPollAddress(uint address) => address >= GCPollPage.Address && address < GCPollPage.Address + GCPollPage.Size;

	/// <summary>
	/// Requests that all threads stop at their next safepoint. Returns false before the scheduler is running,
	/// if a stop is already in progress, if parked threads are still draining, or if the poll page cannot be unmapped.
	/// </summary>
	public static bool RequestStop()
	{
		if (!Scheduler.HasCurrentThread || ParkedCount != 0 || Interlocked.CompareExchange(ref state, Protecting, Idle) != Idle)
			return false;

		if (!GCPollPage.Unmap())
		{
			Interlocked.CompareExchange(ref state, Idle, Protecting);
			return false;
		}

		Interlocked.CompareExchange(ref state, Stopping, Protecting);
		return true;
	}

	/// <summary>
	/// Restores the poll page before releasing parked threads. Returns false if restoration fails.
	/// </summary>
	public static bool Release()
	{
		if (Interlocked.CompareExchange(ref state, Restoring, Stopping) != Stopping)
			return false;

		if (!GCPollPage.Map())
		{
			Interlocked.CompareExchange(ref state, Stopping, Restoring);
			return false;
		}

		Interlocked.CompareExchange(ref state, Idle, Restoring);
		return true;
	}

	/// <summary>
	/// Waits for <paramref name="count"/> threads to be parked. This count does not prove that all mutators
	/// or the requesting thread have been accounted for and must not be used to authorize collection.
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
