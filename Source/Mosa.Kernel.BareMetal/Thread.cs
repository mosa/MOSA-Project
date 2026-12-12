// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public class Thread
{
	public readonly uint Index;

	public uint ID;

	public ThreadStatus Status = ThreadStatus.Empty;
	public Pointer StackTop;
	public Pointer StackBottom;
	public Pointer StackStatePointer;
	public uint Sequence = 0;
	public uint Ticks = 0;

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
