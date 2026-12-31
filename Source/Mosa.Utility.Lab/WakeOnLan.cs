// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;

namespace Mosa.Utility.Lab;

// Wake-on-LAN (protocol 5.5): the magic packet - six 0xFF bytes
// followed by the target MAC sixteen times - sent three times.
// Wake asserts nothing about the resulting state.
public static class WakeOnLan
{
	public static void Send(string mac)
	{
		var bytes = MacAddress.ParseBytes(mac);
		var packet = new byte[102];

		for (var i = 0; i < 6; i++)
			packet[i] = 0xFF;

		for (var repeat = 0; repeat < 16; repeat++)
			bytes.CopyTo(packet, 6 + repeat * 6);

		using var udp = new UdpClient();

		for (var attempt = 0; attempt < 3; attempt++)
			udp.Send(packet, packet.Length, new IPEndPoint(IPAddress.Broadcast, 9));
	}
}
