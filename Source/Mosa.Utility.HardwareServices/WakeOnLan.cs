// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Mosa.Utility.HardwareServices;

public static class WakeOnLan
{
	public static async Task SendAsync(PhysicalAddress target, IPAddress destination, int port, IPAddress source, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentNullException.ThrowIfNull(source);

		var mac = target.GetAddressBytes();
		if (mac.Length != 6 || (mac[0] & 1) != 0 || Array.TrueForAll(mac, b => b == 0))
			throw new ArgumentException("A unicast Ethernet MAC address is required.", nameof(target));
		if (destination.AddressFamily != AddressFamily.InterNetwork || destination.Equals(IPAddress.Any))
			throw new ArgumentException("An IPv4 destination address is required.", nameof(destination));
		if (source.AddressFamily != AddressFamily.InterNetwork || source.Equals(IPAddress.Broadcast))
			throw new ArgumentException("An IPv4 source address is required.", nameof(source));
		if (port is < 1 or > 65535)
			throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");

		var packet = CreatePacket(mac);
		using var socket = new UdpClient(new IPEndPoint(source, 0));
		socket.EnableBroadcast = true;
		await socket.SendAsync(packet, new IPEndPoint(destination, port), token).ConfigureAwait(false);
	}

	public static async Task<int> SendOnDefaultNetworksAsync(PhysicalAddress target, int port, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(target);
		var mac = target.GetAddressBytes();
		if (mac.Length != 6 || (mac[0] & 1) != 0 || Array.TrueForAll(mac, b => b == 0))
			throw new ArgumentException("A unicast Ethernet MAC address is required.", nameof(target));
		if (port is < 1 or > 65535)
			throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");

		var packet = CreatePacket(mac);
		var sent = 0;
		foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
		{
			if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
				continue;

			var properties = network.GetIPProperties();
			if (!properties.GatewayAddresses.Any(gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork && !gateway.Address.Equals(IPAddress.Any)))
				continue;

			var ipv4 = properties.GetIPv4Properties();
			if (ipv4 == null)
				continue;

			foreach (var address in properties.UnicastAddresses)
			{
				if (address.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address.Address) || address.Address.IsIPv6LinkLocal)
					continue;

				var local = address.Address.GetAddressBytes();
				var mask = address.IPv4Mask.GetAddressBytes();
				var broadcast = new byte[4];
				var specificNetwork = false;
				for (var index = 0; index < broadcast.Length; index++)
				{
					broadcast[index] = (byte)(local[index] | ~mask[index]);
					specificNetwork |= mask[index] != 0;
				}
				var destination = new IPAddress(broadcast);
				if (!specificNetwork || destination.Equals(address.Address))
					continue;

				using var socket = new UdpClient(new IPEndPoint(address.Address, 0));
				socket.EnableBroadcast = true;
				await socket.SendAsync(packet, new IPEndPoint(destination, port), token).ConfigureAwait(false);
				sent++;
			}
		}

		if (sent == 0)
			throw new InvalidOperationException("No active IPv4 network with a default gateway is available for Wake-on-LAN.");
		return sent;
	}

	private static byte[] CreatePacket(byte[] mac)
	{
		var packet = new byte[6 + 16 * mac.Length];
		Array.Fill(packet, (byte)0xFF, 0, 6);
		for (var index = 0; index < 16; index++)
			Array.Copy(mac, 0, packet, 6 + index * mac.Length, mac.Length);
		return packet;
	}
}
