// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>Relative scheduler priority. All runnable threads continue to receive processor time.</summary>
/// <remarks>Higher priorities receive longer timer-driven turns; explicit yields and waits end a turn early.</remarks>
public enum SchedulerPriority
{
	Low,
	Medium,
	High
}

[NoSafePoint]
public class Thread
{
	internal const int LegacySlot = 1;
	internal const int RecyclableSlot = 2;

	public readonly uint Index;

	public string Name { get; set; }

	public uint ID;

	internal int ProcessorIndex = -1;
	internal bool ProcessorPinned;
	internal bool ProcessorWorker = false;
	internal int CreationClaim;
	internal int RecyclingClaim;
	internal int RetirementVerified;
	internal int SlotKind;
	internal int SystemCallCompletionClaim = 0;
	internal SystemCallRequest ActiveSystemCall = null;
	internal int ownedMonitorCount;
	internal int IdleWait;
	internal Pointer RecycledStackBottom;
	internal Pointer RecycledStackTop;
	internal int RemainingQuantum;
	private int priorityValue = 5;
	private int status;

	/// <summary>Relative scheduling priority; changes take effect at the next scheduling quantum.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not a supported priority.</exception>
	public SchedulerPriority Priority
	{
		get
		{
			var value = PriorityValue;
			return value <= 3 ? SchedulerPriority.Low : value >= 7 ? SchedulerPriority.High : SchedulerPriority.Medium;
		}
		set => Interlocked.Exchange(ref priorityValue, GetPriorityValue(value));
	}

	internal int PriorityValue => Interlocked.CompareExchange(ref priorityValue, 0, 0);

	internal static int GetPriorityValue(SchedulerPriority priority) => priority switch
	{
		SchedulerPriority.Low => 3,
		SchedulerPriority.Medium => 5,
		SchedulerPriority.High => 7,
		_ => throw new ArgumentOutOfRangeException(nameof(priority))
	};

	public ThreadStatus Status
	{
		get => (ThreadStatus)Interlocked.CompareExchange(ref status, 0, 0);
		set => Interlocked.Exchange(ref status, (int)value);
	}

	/// <summary>Number of distinct monitors owned by this thread, observed atomically.</summary>
	public int OwnedMonitorCount => Interlocked.CompareExchange(ref ownedMonitorCount, 0, 0);

	public Pointer StackTop;
	public Pointer StackBottom;
	public Pointer StackStatePointer;
	internal System.Threading.ThreadStart Start = null;
	public uint Sequence = 0;
	public uint Ticks = 0;

	/// <summary>Scheduler timer interrupts that arrived while this non-idle thread was running.</summary>
	public uint RunTicks = 0;

	internal int GCParked;
	internal Pointer GCPollContext;

	/// <summary>
	/// Indicates that this thread has published a polling fault context and has not yet left the park handler.
	/// </summary>
	public bool IsGCParked => Interlocked.CompareExchange(ref GCParked, 0, 0) != 0;

	/// <summary>
	/// The original platform fault frame, valid only while the stop is active and this thread is parked.
	/// </summary>
	public Pointer GCPollFaultContext => GCPollContext;

	public Thread(uint index)
	{
		Index = index;
	}
}
