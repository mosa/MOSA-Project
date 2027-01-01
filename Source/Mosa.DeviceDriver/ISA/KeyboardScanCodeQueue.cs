// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;

namespace Mosa.DeviceDriver.ISA;

/// <summary>A bounded queue with one serialized interrupt producer and multiple readers.</summary>
internal sealed class KeyboardScanCodeQueue
{
	private const int Capacity = 256;
	private readonly byte[] entries = new byte[Capacity];
	private readonly object readerLock = new();
	private int head;
	private int tail;

	[Mosa.Runtime.NoSafePoint]
	internal bool TryEnqueue(byte value)
	{
		var next = (tail + 1) % Capacity;
		if (next == Interlocked.CompareExchange(ref head, 0, 0))
			return false;

		entries[tail] = value;
		Interlocked.Exchange(ref tail, next);
		return true;
	}

	internal bool TryDequeue(out byte value)
	{
		lock (readerLock)
		{
			if (head == Interlocked.CompareExchange(ref tail, 0, 0))
			{
				value = 0;
				return false;
			}

			value = entries[head];
			Interlocked.Exchange(ref head, (head + 1) % Capacity);
			return true;
		}
	}
}
