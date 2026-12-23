// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Network;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;
using Mosa.Network;
using Mosa.Network.API;

namespace Mosa.BareMetal.Nova;

/// <summary>Opt-in QEMU diagnostic; it does not expose the stack to other threads.</summary>
public static class NetworkProbe
{
	public static void Start()
	{
		if (Scheduler.StartedProcessorCount == 0)
		{
			Run();
			return;
		}

		Scheduler.CreateThreadOnProcessor(Run, 0, "Nova network probe");
		Debug.WriteLine("NETWORK-PROBE: started on scheduler processor 0");
	}

	public static void Run()
	{
		var service = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>();
		var device = service == null ? null : service.GetFirstDevice<INetworkDevice>(DeviceStatus.Online);
		if (device == null)
		{
			Debug.WriteLine("NETWORK-PROBE: no online network device");
			return;
		}
		var frequency = Platform.GetPerformanceCounterFrequency();
		var mask = Platform.GetPerformanceCounterMask();
		if (frequency == 0 || mask == 0)
		{
			Debug.WriteLine("NETWORK-PROBE: no monotonic timer");
			return;
		}
		var mode = BootOptions.GetValue("network-dhcp");
		var ip = BootOptions.GetValue("network-ip");
		var subnet = BootOptions.GetValue("network-mask");
		var gateway = BootOptions.GetValue("network-gateway");
		var dnsServer = BootOptions.GetValue("network-dns");
		var staticConfiguration = default(NetworkConfiguration);
		var hasStatic = ip != null || subnet != null || gateway != null || dnsServer != null;
		if (BootOptions.IsValue("network-dhcp", "") || BootOptions.IsValue("network-ip", "")
			|| BootOptions.IsValue("network-mask", "") || BootOptions.IsValue("network-gateway", "") || BootOptions.IsValue("network-dns", "")
			|| (mode != null && mode != "0" && mode != "1")
			|| (hasStatic && !NetworkConfiguration.TryParseStaticIPv4(ip, subnet, gateway, dnsServer, out staticConfiguration))
			|| (mode == "0" && !hasStatic))
		{
			Debug.WriteLine("NETWORK-PROBE: invalid static network options");
			return;
		}
		staticConfiguration.Address.TryGetIPv4(out var staticAddress);
		staticConfiguration.SubnetMask.TryGetIPv4(out var staticMask);
		staticConfiguration.Gateway.TryGetIPv4(out var staticGateway);
		staticConfiguration.DnsServer.TryGetIPv4(out var staticDns);
		Debug.WriteLine("NETWORK-PROBE: device ", device.Name);
		var stack = new NetworkStack((INetworkDevice)device.DeviceDriver);
		stack.ArpObserver = LogArp;
		var dhcp = new DhcpClient(stack, staticAddress, staticMask, staticGateway, staticDns);
		var dns = new DnsResolver(stack, 53000);
		var udp = stack.BindUdp(53001, 16);
		if (!udp.IsBound)
		{
			Debug.WriteLine("NETWORK-PROBE: UDP port unavailable");
			return;
		}
		var payload = new byte[] { 0x4D, 0x4F, 0x53, 0x41 };
		var received = new byte[32];
		var previous = Platform.ReadPerformanceCounter();
		ulong ticks = 0;
		ulong now = 0;
		var stage = 0;
		var echoed = 0;
		Debug.WriteLine("NETWORK-PROBE: starting DHCP");
		dhcp.Start(0x356A19C2, now, mode != "0");
		while (now < 45000)
		{
			var current = Platform.ReadPerformanceCounter();
			ticks += (current - previous) & mask;
			previous = current;
			now = ticks * 1000 / frequency;
			while (stack.Poll(now)) { }
			stack.Tick(now);
			var configuration = dhcp.Configuration;
			if (stage == 0 && dhcp.State == DhcpState.Fallback && !configuration.IsConfigured)
			{
				Debug.WriteLine("NETWORK-PROBE: DHCP failed; invalid replies ", dhcp.InvalidReplies);
				break;
			}
			if (stage == 0 && (dhcp.State == DhcpState.Bound || (dhcp.State == DhcpState.Fallback && configuration.IsConfigured)))
			{
				Debug.Write("NETWORK-PROBE: ");
				Debug.WriteLine(dhcp.State == DhcpState.Bound ? "DHCP lease acquired" : "static fallback configured");
				WriteIPv4("NETWORK-PROBE: address ", dhcp.Address);
				WriteIPv4("NETWORK-PROBE: subnet mask ", dhcp.Mask);
				WriteIPv4("NETWORK-PROBE: gateway ", dhcp.Gateway);
				WriteIPv4("NETWORK-PROBE: DNS server ", dhcp.Dns);
				if (dhcp.State == DhcpState.Bound)
					WindowsDesktop.ReportNetworkConfiguration(dhcp.Address, dhcp.Gateway, dhcp.Dns);
				if (!configuration.IsConfigured || !stack.BeginPing(configuration.Gateway, 0x4D4F, 1, now, 5000))
				{
					Debug.WriteLine("NETWORK-PROBE: ping send failed");
					break;
				}
				stage = 1;
			}
			if (stage == 1 && stack.PingStatus == PingState.Succeeded)
			{
				Debug.WriteLine("NETWORK-PROBE: ping passed");
				if (!dns.Start("example.com", configuration.DnsServer, 0x3821, now, 8000))
				{
					Debug.WriteLine("NETWORK-PROBE: DNS send failed");
					break;
				}
				stage = 2;
			}
			if (stage == 1 && stack.PingStatus != PingState.Pending)
			{
				Debug.WriteLine("NETWORK-PROBE: ping failed");
				break;
			}
			if (stage == 2 && dns.State == DnsState.Succeeded)
			{
				Debug.WriteLine("NETWORK-PROBE: DNS address ", (ulong)dns.Address);
				if (dns.ResolvedAddress.IsUnspecified || !stack.SendUdp(udp, payload, 0, payload.Length, configuration.Gateway, 23001, now))
				{
					Debug.WriteLine("NETWORK-PROBE: UDP send failed");
					break;
				}
				stage = 3;
			}
			if (stage == 2 && dns.State != DnsState.Pending)
			{
				Debug.WriteLine("NETWORK-PROBE: DNS failed; invalid replies ", dns.InvalidResponses);
				break;
			}
			if (stage == 3 && udp.TryReceiveAddressed(received, 0, received.Length, out var length, out var source, out var port))
			{
				if (length != payload.Length || source != configuration.Gateway || port != 23001 || received[0] != payload[0] || received[1] != payload[1] || received[2] != payload[2] || received[3] != payload[3])
				{
					Debug.WriteLine("NETWORK-PROBE: UDP echo mismatch");
					break;
				}
				Debug.WriteLine("NETWORK-PROBE: UDP echo passed");
				stage = 4;
				for (var i = 0; i < 8; i++)
				{
					payload[3] = (byte)i;
					if (!stack.SendUdp(udp, payload, 0, payload.Length, configuration.Gateway, 23001, now))
					{
						Debug.WriteLine("NETWORK-PROBE: UDP burst send failed");
						stage = -1;
						break;
					}
				}
			}
			while (stage == 4 && udp.TryReceiveAddressed(received, 0, received.Length, out var burstLength, out var burstSource, out var burstPort))
			{
				if (burstLength != payload.Length || burstSource != configuration.Gateway || burstPort != 23001 || received[0] != 0x4D || received[1] != 0x4F || received[2] != 0x53 || received[3] >= 8 || (echoed & (1 << received[3])) != 0)
				{
					Debug.WriteLine("NETWORK-PROBE: UDP burst mismatch");
					stage = -1;
					break;
				}
				echoed |= 1 << received[3];
			}
			if (stage == 4 && echoed == 0xFF)
			{
				Debug.WriteLine("NETWORK-PROBE: UDP burst passed");
				break;
			}
			if (stage < 0)
				break;
			Platform.Scheduler.Idle();
		}
		if (now >= 45000)
			Debug.WriteLine("NETWORK-PROBE: timed out at stage ", (ulong)stage);
		var deviceStatistics = ((INetworkDevice)device.DeviceDriver).GetStatistics();
		Debug.WriteLine("NETWORK-PROBE: device RX packets ", deviceStatistics.ReceivePackets);
		Debug.WriteLine("NETWORK-PROBE: device RX bytes ", deviceStatistics.ReceiveBytes);
		Debug.WriteLine("NETWORK-PROBE: device RX errors ", deviceStatistics.ReceiveErrors);
		Debug.WriteLine("NETWORK-PROBE: device TX packets ", deviceStatistics.TransmitPackets);
		Debug.WriteLine("NETWORK-PROBE: device TX bytes ", deviceStatistics.TransmitBytes);
		Debug.WriteLine("NETWORK-PROBE: device TX rejected ", deviceStatistics.TransmitRejected);
		Debug.WriteLine("NETWORK-PROBE: ethernet RX ", stack.Statistics.EthernetPacketsReceived);
		Debug.WriteLine("NETWORK-PROBE: ethernet RX bytes ", stack.Statistics.EthernetBytesReceived);
		Debug.WriteLine("NETWORK-PROBE: ethernet TX ", stack.Statistics.EthernetPacketsSent);
		Debug.WriteLine("NETWORK-PROBE: ethernet TX bytes ", stack.Statistics.EthernetBytesSent);
		Debug.WriteLine("NETWORK-PROBE: IPv4 RX ", stack.Statistics.IPv4PacketsReceived);
		Debug.WriteLine("NETWORK-PROBE: UDP RX ", stack.Statistics.UdpPacketsReceived);
		Debug.WriteLine("NETWORK-PROBE: UDP no port ", stack.Statistics.UdpNoPortDrops);
		Debug.WriteLine("NETWORK-PROBE: ethernet destination drops ", stack.Statistics.EthernetDestinationDrops);
		Debug.WriteLine("NETWORK-PROBE: last filtered destination ", stack.Statistics.LastFilteredDestination);
		Debug.WriteLine("NETWORK-PROBE: unsupported ether types ", stack.Statistics.UnsupportedEtherTypeDrops);
		Debug.WriteLine("NETWORK-PROBE: malformed ", stack.Statistics.MalformedDrops);
		Debug.WriteLine("NETWORK-PROBE: bad checksums ", stack.Statistics.BadChecksumDrops);
		Debug.WriteLine("NETWORK-PROBE: pool in use ", (ulong)stack.Pool.InUseCount);
		Debug.WriteLine("NETWORK-PROBE: done");
		for (;;)
			Platform.Scheduler.Idle();
	}

	private static void LogArp(ArpMessage message)
	{
		Debug.Write("NETWORK-ARP: ");
		Debug.WriteLine(message.Operation == Arp.Request ? "request" : "reply");
		WriteIPv4("  sender IP ", message.SenderProtocol);
		Debug.Write("  sender MAC ");
		Debug.WriteLine(new Hex(message.SenderHardware.Value));
		WriteIPv4("  target IP ", message.TargetProtocol);
		Debug.Write("  target MAC ");
		Debug.WriteLine(new Hex(message.TargetHardware.Value));
	}

	private static void WriteIPv4(string label, uint address)
	{
		Debug.Write(label);
		Debug.Write((ulong)((address >> 24) & 0xFF));
		Debug.Write((byte)'.');
		Debug.Write((ulong)((address >> 16) & 0xFF));
		Debug.Write((byte)'.');
		Debug.Write((ulong)((address >> 8) & 0xFF));
		Debug.Write((byte)'.');
		Debug.Write((ulong)(address & 0xFF));
		Debug.WriteLine();
	}
}
