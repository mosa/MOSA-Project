// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Network;

public readonly struct ArpMessage
{
	public ushort Operation { get; }
	public MacAddress SenderHardware { get; }
	public uint SenderProtocol { get; }
	public MacAddress TargetHardware { get; }
	public uint TargetProtocol { get; }

	public ArpMessage(ushort operation, MacAddress senderHardware, uint senderProtocol, MacAddress targetHardware, uint targetProtocol)
	{
		Operation = operation;
		SenderHardware = senderHardware;
		SenderProtocol = senderProtocol;
		TargetHardware = targetHardware;
		TargetProtocol = targetProtocol;
	}
}

/// <summary>Ethernet/IPv4 ARP wire format. IPv4 addresses use network byte order.</summary>
public static class Arp
{
	public const int MessageSize = 28;
	public const ushort Request = 1;
	public const ushort Reply = 2;

	public static bool TryParse(byte[] buffer, int offset, int length, out ArpMessage message)
	{
		message = default;
		if (buffer == null || offset < 0 || length < MessageSize || offset > buffer.Length - length)
			return false;
		if (NetworkByteOrder.Read16(buffer, offset) != 1 || NetworkByteOrder.Read16(buffer, offset + 2) != Ethernet.IPv4Type
			|| buffer[offset + 4] != 6 || buffer[offset + 5] != 4)
			return false;
		var operation = NetworkByteOrder.Read16(buffer, offset + 6);
		if (operation != Request && operation != Reply)
			return false;
		MacAddress.TryRead(buffer, offset + 8, out var sender);
		MacAddress.TryRead(buffer, offset + 18, out var target);
		message = new ArpMessage(operation, sender, NetworkByteOrder.Read32(buffer, offset + 14), target, NetworkByteOrder.Read32(buffer, offset + 24));
		return true;
	}

	public static bool TryAppend(Packet packet, ArpMessage message)
	{
		if (packet == null || (message.Operation != Request && message.Operation != Reply))
			return false;
		var offset = packet.Offset + packet.Length;
		if (!packet.TryAppend(MessageSize))
			return false;
		var buffer = packet.Buffer;
		NetworkByteOrder.Write16(buffer, offset, 1);
		NetworkByteOrder.Write16(buffer, offset + 2, Ethernet.IPv4Type);
		buffer[offset + 4] = 6;
		buffer[offset + 5] = 4;
		NetworkByteOrder.Write16(buffer, offset + 6, message.Operation);
		message.SenderHardware.Write(buffer, offset + 8);
		NetworkByteOrder.Write32(buffer, offset + 14, message.SenderProtocol);
		message.TargetHardware.Write(buffer, offset + 18);
		NetworkByteOrder.Write32(buffer, offset + 24, message.TargetProtocol);
		return true;
	}
}
