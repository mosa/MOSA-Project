// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Network;

/// <summary>
/// A fixed pool owned exclusively by the network stack thread.
/// </summary>
public sealed class PacketPool
{
	public const int BufferSize = 2048;
	public const int DefaultHeadroom = 64;

	private Packet free;

	public int Capacity { get; }
	public int FreeCount { get; private set; }
	public int InUseCount => Capacity - FreeCount;
	public int HighWaterMark { get; private set; }
	public ulong ExhaustionCount { get; private set; }

	public PacketPool(int capacity)
	{
		if (capacity <= 0)
			throw new ArgumentOutOfRangeException(nameof(capacity));

		Capacity = capacity;
		FreeCount = capacity;
		for (var i = 0; i < capacity; i++)
		{
			var packet = new Packet(this);
			packet.Next = free;
			free = packet;
		}
	}

	public Packet Rent()
	{
		if (free == null)
		{
			ExhaustionCount++;
			return null;
		}

		var packet = free;
		free = packet.Next;
		packet.Next = null;
		packet.InUse = true;
		packet.Reset();
		FreeCount--;
		if (InUseCount > HighWaterMark)
			HighWaterMark = InUseCount;
		return packet;
	}

	public bool Return(Packet packet)
	{
		if (packet == null || packet.Owner != this || !packet.InUse)
			return false;

		packet.InUse = false;
		packet.Next = free;
		free = packet;
		FreeCount++;
		return true;
	}
}

/// <summary>
/// A reusable packet with space for prepending link and network headers.
/// </summary>
public sealed class Packet
{
	internal PacketPool Owner { get; }
	internal Packet Next { get; set; }
	internal bool InUse { get; set; }

	public byte[] Buffer { get; }
	public int Offset { get; private set; }
	public int Length { get; private set; }

	internal Packet(PacketPool owner)
	{
		Owner = owner;
		Buffer = new byte[PacketPool.BufferSize];
	}

	internal void Reset()
	{
		Offset = PacketPool.DefaultHeadroom;
		Length = 0;
	}

	public bool TryAppend(int length)
	{
		if (!InUse || length < 0 || length > Buffer.Length - Offset - Length)
			return false;

		Length += length;
		return true;
	}

	public bool TryPrepend(int length)
	{
		if (!InUse || length < 0 || length > Offset)
			return false;

		Offset -= length;
		Length += length;
		return true;
	}

	public bool TryRemovePrefix(int length)
	{
		if (!InUse || length < 0 || length > Length)
			return false;

		Offset += length;
		Length -= length;
		return true;
	}
}
