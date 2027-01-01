// Copyright (c) MOSA Project. Licensed under the New BSD License.

// Copied from Mosa.Utility.HardwareDebugger/ProxyDhcpServer.cs (spec 21.1:
// copy in, don't call into). Adapted to the lab: per-device
// targets and boot files arrive through delegates, so devices
// registered after startup are served without a restart.

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Mosa.Utility.Lab;

/// <summary>Provides PXE boot information, never an address lease.</summary>
public static class ProxyDhcpServer
{
	public static PhysicalAddress[] ParseTargetMacs(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		var parts = value.Split(',').Select(part => part.Trim().Replace(":", "").Replace("-", "")).ToArray();

		if (parts.Any(part => part.Length != 12 || part.Any(character => !Uri.IsHexDigit(character))))
			throw new ArgumentException("Every target MAC must contain six hexadecimal bytes, separated by commas.", nameof(value));

		var targets = parts.Select(PhysicalAddress.Parse).Distinct().ToArray();
		ValidateTargetMacs(targets);
		return targets;
	}

	private static void ValidateTargetMacs(IReadOnlyCollection<PhysicalAddress> targets)
	{
		ArgumentNullException.ThrowIfNull(targets);
		if (targets.Count == 0)
			throw new ArgumentException("At least one target MAC address is required.", nameof(targets));

		foreach (var target in targets)
		{
			ArgumentNullException.ThrowIfNull(target);
			var bytes = target.GetAddressBytes();

			if (bytes.Length != 6 || (bytes[0] & 1) != 0 || Array.TrueForAll(bytes, b => b == 0))
				throw new ArgumentException("A unicast Ethernet MAC address is required for every target.", nameof(targets));
		}
	}

	public static Task RunAsync(IPAddress address, int port, IPAddress bootServer, Func<IReadOnlyCollection<byte[]>> targetsProvider, Func<byte[], bool, string> bootFileFor, Action<string> output, CancellationToken token, Action<byte[], string> served = null, Action activity = null, bool raspberryPi = false)
		=> RunAsyncCore(address, port, bootServer, targetsProvider, bootFileFor, output, token, served, activity, raspberryPi, null);

	internal static Task RunAsyncWithArchitecture(IPAddress address, int port, IPAddress bootServer, Func<IReadOnlyCollection<byte[]>> targetsProvider, Func<byte[], bool, string> bootFileFor, Action<string> output, CancellationToken token, Action<byte[], string, int> servedWithArchitecture)
		=> RunAsyncCore(address, port, bootServer, targetsProvider, bootFileFor, output, token, null, null, false, servedWithArchitecture);

	private static async Task RunAsyncCore(IPAddress address, int port, IPAddress bootServer, Func<IReadOnlyCollection<byte[]>> targetsProvider, Func<byte[], bool, string> bootFileFor, Action<string> output, CancellationToken token, Action<byte[], string> served, Action activity, bool raspberryPi, Action<byte[], string, int> servedWithArchitecture)
	{
		ArgumentNullException.ThrowIfNull(address);
		ArgumentNullException.ThrowIfNull(bootServer);
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(targetsProvider);
		ArgumentNullException.ThrowIfNull(bootFileFor);
		if (address.AddressFamily != AddressFamily.InterNetwork || address.Equals(IPAddress.Any) || address.Equals(IPAddress.Broadcast))
			throw new ArgumentException("A specific IPv4 address is required.", nameof(address));
		if (bootServer.AddressFamily != AddressFamily.InterNetwork || bootServer.Equals(IPAddress.Any) || bootServer.Equals(IPAddress.Broadcast))
			throw new ArgumentException("A specific IPv4 boot server is required.", nameof(bootServer));

		using var socket = new UdpClient(AddressFamily.InterNetwork);
		socket.EnableBroadcast = true;
		if (OperatingSystem.IsWindows())
		{
			var network = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
				n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(address)));
			var index = network?.GetIPProperties().GetIPv4Properties()?.Index
				?? throw new ArgumentException("The server address is not assigned to a local IPv4 interface.", nameof(address));
			const SocketOptionName IpUnicastInterface = (SocketOptionName)31;
			socket.Client.SetSocketOption(SocketOptionLevel.IP, IpUnicastInterface, IPAddress.HostToNetworkOrder(index));
			output($"[PROXYDHCP] Outgoing interface: {network.Name} (index {index}).");
		}
		// DHCP discovery is broadcast and may not reach a socket bound to a unicast address.
		socket.Client.Bind(new IPEndPoint(IPAddress.Any, port));
		output($"[PROXYDHCP] Listening on all interfaces, UDP {port}; server {address}.");
		try
		{
			while (true)
			{
				var received = await socket.ReceiveAsync(token).ConfigureAwait(false);
				var request = received.Buffer;
				var mac = MatchTarget(request, targetsProvider().ToArray());

				if (mac == null)
					continue;

				activity?.Invoke();
				var response = BuildResponse(request, address, bootServer, mac, (uefi, _) => bootFileFor(mac, uefi), port, out var destination, out var firmwareArchitecture, raspberryPi);

				if (response != null)
				{
					await socket.SendAsync(response, destination, token).ConfigureAwait(false);
					var fileLength = Array.IndexOf(response, (byte)0, 108, 128) - 108;
					var bootFile = Encoding.ASCII.GetString(response, 108, fileLength);
					var protocol = raspberryPi ? "[PI]" : "[PXE]";
					output($"{protocol} UDP {port}: boot {bootFile} via {bootServer}, target {new PhysicalAddress(mac)}");
					served?.Invoke(mac, bootFile);
					servedWithArchitecture?.Invoke(mac, bootFile, firmwareArchitecture);
				}
				else
					output($"[PXE] UDP {port}: ignored (invalid or unsupported), target {new PhysicalAddress(mac)}");
			}
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested) { }
	}

	internal static byte[] MatchTarget(byte[] request, byte[][] macs)
	{
		if (request.Length < 34)
			return null;

		foreach (var mac in macs)
			if (request.AsSpan(28, 6).SequenceEqual(mac))
				return mac;

		return null;
	}

	private static void ValidateBootFile(string file, string parameter)
	{
		if (string.IsNullOrEmpty(file) || file.Length > 127) throw new ArgumentException("Boot file must contain 1 to 127 ASCII characters.", parameter);
		foreach (var c in file)
			if (c < 32 || c > 126) throw new ArgumentException("Boot file must contain printable ASCII characters.", parameter);
	}

	internal static byte[] BuildResponse(byte[] request, IPAddress server, IPAddress bootServer, byte[] mac, Func<bool, bool, string> chooseBootFile, int port, out IPEndPoint destination, bool raspberryPi = false)
		=> BuildResponse(request, server, bootServer, mac, chooseBootFile, port, out destination, out _, raspberryPi);

	internal static byte[] BuildResponse(byte[] request, IPAddress server, IPAddress bootServer, byte[] mac, Func<bool, bool, string> chooseBootFile, int port, out IPEndPoint destination, out int firmwareArchitecture, bool raspberryPi = false)
	{
		destination = null;
		firmwareArchitecture = 0;
		if (request.Length < 240 || request[0] != 1 || request[1] != 1 || request[2] != 6 ||
			request[236] != 99 || request[237] != 130 || request[238] != 83 || request[239] != 99)
			return null;
		for (var i = 0; i < 6; i++) if (request[28 + i] != mac[i]) return null;

		byte[] messageType = null, vendor = null, architecture = null, serverId = null, vendorOptions = null;
		var isIpxe = false;
		var ended = false;
		for (var offset = 240; offset < request.Length;)
		{
			var code = request[offset++];

			if (code == 0) continue;
			if (code == 255) { ended = true; break; }
			if (offset == request.Length) return null;
			var length = request[offset++];

			if (length > request.Length - offset) return null;
			if (code == 52) return null; // Option overload is intentionally not supported.
			if (code == 175 || (code == 77 && (request.AsSpan(offset, length).SequenceEqual("iPXE"u8) || request.AsSpan(offset, length).SequenceEqual("\x04iPXE"u8))))
				isIpxe = true;
			if (code == 43 || code == 53 || code == 60 || code == 93 || code == 54)
			{
				var value = new byte[length];
				Array.Copy(request, offset, value, 0, length);
				switch (code)
				{
					case 43: if (vendorOptions != null) return null; vendorOptions = value; break;
					case 53: if (messageType != null) return null; messageType = value; break;
					case 60: if (vendor != null) return null; vendor = value; break;
					case 93: if (architecture != null) return null; architecture = value; break;
					case 54: if (serverId != null) return null; serverId = value; break;
				}
			}
			offset += length;
		}
		if (!ended || messageType == null || messageType.Length != 1 || (messageType[0] != 1 && messageType[0] != 3) || vendor == null) return null;
		if (port == 4011 && messageType[0] != 3) return null;
		var vendorText = Encoding.ASCII.GetString(vendor);

		if (vendorText != "PXEClient" && !vendorText.StartsWith("PXEClient:", StringComparison.Ordinal)) return null;
		if (serverId != null && serverId.Length != 4) return null;
		byte[] bootItem = null;
		if (messageType[0] == 3 && vendorOptions != null && !TryReadBootItem(vendorOptions, out bootItem)) return null;
		if (messageType[0] == 3)
		{
			if (serverId != null && !new IPAddress(serverId).Equals(server)) return null;
			// A boot item identifies PXE boot discovery on the shared DHCP port.
			if (port != 4011 && serverId == null && bootItem == null) return null;
		}

		var bios = false;
		var uefi = false;
		var piArchitecture = false;

		if (architecture == null)
		{
			const string prefix = "PXEClient:Arch:";
			if (vendorText.StartsWith(prefix, StringComparison.Ordinal))
			{
				if (vendorText.Length < prefix.Length + 5 || !int.TryParse(vendorText.AsSpan(prefix.Length, 5), out var value)) return null;
				firmwareArchitecture = value;
				bios = value == 0;
				uefi = value == 7 || value == 9;
			}
			else
			{
				firmwareArchitecture = 0;
				bios = vendorText == "PXEClient";
			}
		}
		else
		{
			if (architecture.Length == 0 || architecture.Length % 2 != 0) return null;
			firmwareArchitecture = (architecture[0] << 8) | architecture[1];
			for (var i = 0; i < architecture.Length; i += 2)
			{
				var value = (architecture[i] << 8) | architecture[i + 1];

				if (value == 0)
				{
					bios = true;
					piArchitecture = true;
				}
				if (value == 7 || value == 9) uefi = true;
			}
		}
		if (raspberryPi && !piArchitecture) return null;
		if (!bios && !uefi) return null;
		var bootFile = raspberryPi ? "bootcode.bin" : chooseBootFile(uefi, isIpxe);

		if (bootFile == null) return null;
		try
		{
			ValidateBootFile(bootFile, nameof(bootFile));
		}
		catch (ArgumentException)
		{
			return null;
		}
		var response = new byte[240];
		response[0] = 2;
		response[1] = 1;
		response[2] = 6;
		Array.Copy(request, 4, response, 4, 8); // xid, seconds, flags
		Array.Copy(request, 12, response, 12, 4); // ciaddr; yiaddr stays zero
		Array.Copy(bootServer.GetAddressBytes(), 0, response, 20, 4);
		Array.Copy(request, 24, response, 24, 20); // giaddr and chaddr
		Array.Copy(Encoding.ASCII.GetBytes(bootFile), 0, response, 108, bootFile.Length);
		response[236] = 99; response[237] = 130; response[238] = 83; response[239] = 99;
		var result = new List<byte>(response);
		AddOption(result, 53, new byte[] { messageType[0] == 1 ? (byte)2 : (byte)5 });
		AddOption(result, 54, server.GetAddressBytes());
		AddOption(result, 60, Encoding.ASCII.GetBytes("PXEClient"));
		AddOption(result, 66, Encoding.ASCII.GetBytes(bootServer.ToString()));
		AddOption(result, 67, Encoding.ASCII.GetBytes(bootFile));
		var pxeOptions = new List<byte> { 6, 1, 8 };

		if (bootItem != null) AddOption(pxeOptions, 71, bootItem);
		pxeOptions.Add(255);
		AddOption(result, 43, pxeOptions.ToArray());
		result.Add(255);

		var relay = new IPAddress(request.AsSpan(24, 4));
		var client = new IPAddress(request.AsSpan(12, 4));

		if (!relay.Equals(IPAddress.Any)) destination = new IPEndPoint(relay, 67);
		else if ((request[10] & 0x80) == 0 && !client.Equals(IPAddress.Any)) destination = new IPEndPoint(client, 68);
		else destination = new IPEndPoint(IPAddress.Broadcast, 68);
		return result.ToArray();
	}

	private static bool TryReadBootItem(byte[] options, out byte[] bootItem)
	{
		bootItem = null;
		for (var offset = 0; offset < options.Length;)
		{
			var code = options[offset++];

			if (code == 0) continue;
			if (code == 255) return true;
			if (offset == options.Length) return false;
			var length = options[offset++];

			if (length > options.Length - offset) return false;
			if (code == 71)
			{
				if (bootItem != null || length != 4 || options[offset] != 0 || options[offset + 1] != 0 || options[offset + 2] != 0 || options[offset + 3] != 0)
					return false;
				bootItem = options.AsSpan(offset, length).ToArray();
			}
			offset += length;
		}
		return true;
	}

	private static void AddOption(List<byte> packet, byte code, byte[] value)
	{
		packet.Add(code);
		packet.Add((byte)value.Length);
		packet.AddRange(value);
	}
}
