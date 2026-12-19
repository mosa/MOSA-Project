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
	private static Thread coordinator;

	/// <summary>
	/// True while a collector has requested that all threads stop at their next safepoint.
	/// </summary>
	public static bool IsStopRequested => Interlocked.CompareExchange(ref state, Idle, Idle) != Idle;

	/// <summary>
	/// The number of threads currently parked at a safepoint.
	/// </summary>
	public static int ParkedCount => Interlocked.CompareExchange(ref parkedCount, 0, 0);

	/// <summary>
	/// Identifies the current coordinator. Its own mutator context is not captured by this protocol.
	/// </summary>
	public static bool IsCoordinator(Thread thread) => thread != null && thread == coordinator;

	/// <summary>
	/// Determines whether a faulting address belongs to the GC poll page.
	/// </summary>
	public static bool IsPollAddress(uint address) => address >= GCPollPage.Address && address < GCPollPage.Address + GCPollPage.Size;

	/// <summary>
	/// Requests that all threads stop at their next safepoint. Returns false before the scheduler is running,
	/// when multiple scheduler slots exist, if a stop is already in progress, if parked threads are still draining,
	/// or if the poll page cannot be unmapped. Multicore stop and TLB invalidation are not yet coordinated.
	/// </summary>
	public static bool RequestStop()
	{
		if (!Scheduler.HasCurrentThread || Platform.Scheduler.GetProcessorSlotCount() != 1 || ParkedCount != 0 ||
			Interlocked.CompareExchange(ref state, Protecting, Idle) != Idle)
			return false;

		coordinator = Scheduler.GetCurrentThread();

		if (!GCPollPage.Unmap())
		{
			coordinator = null;
			Interlocked.CompareExchange(ref state, Idle, Protecting);
			return false;
		}

		Interlocked.CompareExchange(ref state, Stopping, Protecting);
		Platform.Interrupt.BroadcastFixedVector(249);
		return true;
	}

	/// <summary>
	/// Restores the poll page before releasing parked threads. Only the coordinator can release a stop.
	/// Returns false when no owned stop is active or restoration fails.
	/// </summary>
	public static bool Release()
	{
		if (Scheduler.GetCurrentThread() != coordinator || coordinator == null
			|| Interlocked.CompareExchange(ref state, Restoring, Stopping) != Stopping)
			return false;

		if (!GCPollPage.Map())
		{
			Interlocked.CompareExchange(ref state, Stopping, Restoring);
			return false;
		}

		coordinator = null;
		Interlocked.CompareExchange(ref state, Idle, Restoring);
		return true;
	}

	/// <summary>
	/// Waits for <paramref name="count"/> threads to be parked. This count does not prove that all mutators
	/// or the requesting thread have been accounted for and must not be used to authorize collection.
	/// </summary>
	public static void WaitForParked(int count)
	{
		var mutators = Scheduler.StartedProcessorCount - 1;
		if (mutators < 0)
			mutators = 0;
		if (count < mutators)
			count = mutators;

		while (ParkedCount < count)
		{
			Platform.Interrupt.Enable();
			Platform.Scheduler.Yield();
		}
	}

	/// <summary>
	/// Called with interrupts disabled from the page-fault handler. The original fault frame remains on the
	/// thread's stack while nested scheduler interrupts use <see cref="Thread.StackStatePointer"/>.
	/// Returns false when the thread or frame cannot be accounted for.
	/// </summary>
	public static bool Park(Pointer faultContext, uint frameSize)
	{
		if (!IsStopRequested)
			return true;

		var thread = Scheduler.GetCurrentThread();
		if (thread == null || frameSize == 0 || faultContext.IsNull || faultContext < thread.StackBottom
			|| faultContext >= thread.StackTop || faultContext + frameSize < faultContext
			|| faultContext + frameSize > thread.StackTop || thread.IsGCParked)
			return false;

		thread.GCPollContext = faultContext;
		Interlocked.CompareExchange(ref thread.GCParked, 1, 0);
		Interlocked.Increment(ref parkedCount);

		while (IsStopRequested)
		{
			Platform.Interrupt.Enable();
			Platform.Scheduler.Yield();
		}

		Interlocked.CompareExchange(ref thread.GCParked, 0, 1);
		thread.GCPollContext = Pointer.Zero;
		Interlocked.Decrement(ref parkedCount);
		return true;
	}
}
