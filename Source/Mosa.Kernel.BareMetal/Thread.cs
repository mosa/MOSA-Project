// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public class Thread
{
	internal const int LegacySlot = 1;
	internal const int RecyclableSlot = 2;

	public readonly uint Index;

	public string Name { get; set; }

	public uint ID;

	internal int ProcessorIndex = -1;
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
	private int status;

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
