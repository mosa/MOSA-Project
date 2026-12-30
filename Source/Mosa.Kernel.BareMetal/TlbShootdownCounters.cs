// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public enum TlbShootdownOperation
{
	Other,
	Unmap,
	Protect,
	Free
}

[NoSafePoint]
public sealed class TlbShootdownCounters
{
	private const int OperationCount = 4;
	private readonly int[] requests;
	private readonly int[] acknowledgements;

	internal TlbShootdownCounters(int processors)
	{
		requests = new int[processors * OperationCount];
		acknowledgements = new int[processors * OperationCount];
	}

	public int ProcessorCount => requests.Length / OperationCount;

	public uint GetRequests(int processor, TlbShootdownOperation operation)
		=> unchecked((uint)Interlocked.CompareExchange(ref requests[GetIndex(processor, operation)], 0, 0));

	public uint GetAcknowledgements(int processor, TlbShootdownOperation operation)
		=> unchecked((uint)Interlocked.CompareExchange(ref acknowledgements[GetIndex(processor, operation)], 0, 0));

	internal void RecordRequest(int processor, TlbShootdownOperation operation)
		=> Increment(ref requests[GetIndex(processor, operation)]);

	internal void RecordAcknowledgement(int processor, TlbShootdownOperation operation)
		=> Increment(ref acknowledgements[GetIndex(processor, operation)]);

	private static void Increment(ref int value)
	{
		var previous = Interlocked.CompareExchange(ref value, 0, 0);
		while (true)
		{
			var observed = Interlocked.CompareExchange(ref value, unchecked(previous + 1), previous);
			if (observed == previous)
				return;
			previous = observed;
		}
	}

	private int GetIndex(int processor, TlbShootdownOperation operation)
	{
		if (processor < 0 || processor >= ProcessorCount || (uint)operation >= OperationCount)
			throw new System.ArgumentOutOfRangeException();

		return processor * OperationCount + (int)operation;
	}
}
