// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Network.API;

namespace Mosa.Network;

internal interface IUdpReceiver
{
	void OnUdpReceived(ulong nowMilliseconds);
}

/// <summary>A generation-checked UDP binding, accessed only by the owning stack thread.</summary>
public readonly struct UdpPort
{
	private readonly UdpPortSlot slot;
	private readonly ulong generation;

	internal UdpPort(UdpPortSlot slot)
	{
		this.slot = slot;
		generation = slot.Generation;
	}

	public bool IsBound => slot != null && slot.Bound && slot.Generation == generation;
	public ushort Port => IsBound ? slot.Port : (ushort)0;
	public int QueuedCount => IsBound ? slot.QueuedCount : 0;
	internal UdpPortSlot Slot => IsBound ? slot : null;

	/// <summary>Receives a datagram with an address-family-neutral source address.</summary>
	public bool TryReceiveAddressed(byte[] buffer, int offset, int length, out int received, out NetworkAddress source, out ushort sourcePort)
	{
		var success = TryReceive(buffer, offset, length, out received, out var ipv4, out sourcePort);
		source = success ? NetworkAddress.FromIPv4NetworkOrder(ipv4) : default;
		return success;
	}

	/// <summary>Copies and removes a complete datagram. Too-small buffers leave the datagram queued.</summary>
	public bool TryReceive(byte[] buffer, int offset, int length, out int received, out uint source, out ushort sourcePort)
	{
		if (IsBound)
			return slot.TryReceive(buffer, offset, length, out received, out source, out sourcePort);
		received = 0;
		source = 0;
		sourcePort = 0;
		return false;
	}
}

internal sealed class UdpPortSlot
{
	private struct Datagram
	{
		public Packet Packet;
		public uint Source;
		public ushort SourcePort;
	}

	private readonly Datagram[] queue;
	private readonly NetworkStack owner;
	private IUdpReceiver receiver;
	private int head;
	private int count;
	private int capacity;

	internal ulong Generation { get; private set; }
	internal bool Bound { get; private set; }
	internal ushort Port { get; private set; }
	internal int QueuedCount => count;
	internal bool Full => count == capacity;
	internal bool CanBind => !Bound && Generation != ulong.MaxValue;

	internal UdpPortSlot(NetworkStack owner, int maxCapacity)
	{
		this.owner = owner;
		queue = new Datagram[maxCapacity];
	}

	internal UdpPort Bind(ushort port, int receiveCapacity)
	{
		Generation++;
		Port = port;
		capacity = receiveCapacity;
		Bound = true;
		return new UdpPort(this);
	}

	internal void SetReceiver(IUdpReceiver value) => receiver = value;

	internal void Enqueue(Packet packet, uint source, ushort sourcePort, ulong nowMilliseconds)
	{
		var index = (head + count) % queue.Length;
		queue[index].Packet = packet;
		queue[index].Source = source;
		queue[index].SourcePort = sourcePort;
		count++;
		receiver?.OnUdpReceived(nowMilliseconds);
	}

	internal bool TryReceive(byte[] buffer, int offset, int length, out int received, out uint source, out ushort sourcePort)
	{
		received = 0;
		source = 0;
		sourcePort = 0;
		if (buffer == null || offset < 0 || length < 0 || offset > buffer.Length - length || count == 0)
			return false;
		var item = queue[head];
		if (item.Packet.Length > length)
			return false;
		for (var i = 0; i < item.Packet.Length; i++)
			buffer[offset + i] = item.Packet.Buffer[item.Packet.Offset + i];
		received = item.Packet.Length;
		source = item.Source;
		sourcePort = item.SourcePort;
		owner.Pool.Return(item.Packet);
		queue[head].Packet = null;
		head = (head + 1) % queue.Length;
		count--;
		return true;
	}

	internal void Clear()
	{
		while (count > 0)
		{
			owner.Pool.Return(queue[head].Packet);
			queue[head].Packet = null;
			head = (head + 1) % queue.Length;
			count--;
		}
		receiver = null;
		Bound = false;
	}
}
