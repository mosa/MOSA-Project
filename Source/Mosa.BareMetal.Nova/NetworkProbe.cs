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
		Debug.WriteLineM1("I", "network", "probe.started", "processor", 0UL);
	}

	public static void Run()
	{
		var service = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>();
		var device = service == null ? null : service.GetFirstDevice<INetworkDevice>(DeviceStatus.Online);
		if (device == null)
		{
			Debug.WriteLineM1("W", "network", "device.unavailable");
			return;
		}
		var frequency = Platform.GetPerformanceCounterFrequency();
		var mask = Platform.GetPerformanceCounterMask();
		if (frequency == 0 || mask == 0)
		{
			Debug.WriteLineM1("W", "network", "probe.timer_unavailable");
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
			Debug.WriteLineM1("E", "network", "configuration.invalid");
			return;
		}
		staticConfiguration.Address.TryGetIPv4(out var staticAddress);
		staticConfiguration.SubnetMask.TryGetIPv4(out var staticMask);
		staticConfiguration.Gateway.TryGetIPv4(out var staticGateway);
		staticConfiguration.DnsServer.TryGetIPv4(out var staticDns);
		Debug.WriteLineM1("I", "network", "device.selected", "name", device.Name);
		var stack = new NetworkStack((INetworkDevice)device.DeviceDriver);
		stack.ArpObserver = LogArp;
		var dhcp = new DhcpClient(stack, staticAddress, staticMask, staticGateway, staticDns);
		var dns = new DnsResolver(stack, 53000);
		var udp = stack.BindUdp(53001, 16);
		if (!udp.IsBound)
		{
			Debug.WriteLineM1("W", "network", "udp.bind_failed", "port", 53001UL);
			return;
		}
		var payload = new byte[] { 0x4D, 0x4F, 0x53, 0x41 };
		var received = new byte[32];
		var previous = Platform.ReadPerformanceCounter();
		ulong ticks = 0;
		ulong now = 0;
		var stage = 0;
		var echoed = 0;
		Debug.WriteLineM1("I", "network", "dhcp.started", "enabled", mode != "0" ? 1UL : 0UL);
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
				Debug.WriteLineM1("W", "network", "dhcp.failed", "invalid_replies", dhcp.InvalidReplies);
				break;
			}
			if (stage == 0 && (dhcp.State == DhcpState.Bound || (dhcp.State == DhcpState.Fallback && configuration.IsConfigured)))
			{
				Debug.WriteLineM1("I", "network", dhcp.State == DhcpState.Bound ? "dhcp.lease_acquired" : "dhcp.static_fallback.configured");
				Debug.WriteLineM1IPv4("I", "network", "configuration.address", "ipv4", dhcp.Address);
				Debug.WriteLineM1IPv4("I", "network", "configuration.subnet_mask", "ipv4", dhcp.Mask);
				Debug.WriteLineM1IPv4("I", "network", "configuration.gateway", "ipv4", dhcp.Gateway);
				Debug.WriteLineM1IPv4("I", "network", "configuration.dns_server", "ipv4", dhcp.Dns);
				if (dhcp.State == DhcpState.Bound)
					WindowsDesktop.ReportNetworkConfiguration(dhcp.Address, dhcp.Gateway, dhcp.Dns);
				if (!configuration.IsConfigured || !stack.BeginPing(configuration.Gateway, 0x4D4F, 1, now, 5000))
				{
					Debug.WriteLineM1("W", "network", "ping.send_failed");
					break;
				}
				stage = 1;
			}
			if (stage == 1 && stack.PingStatus == PingState.Succeeded)
			{
				Debug.WriteLineM1("I", "network", "ping.passed");
				if (!dns.Start("example.com", configuration.DnsServer, 0x3821, now, 8000))
				{
					Debug.WriteLineM1("W", "network", "dns.send_failed");
					break;
				}
				stage = 2;
			}
			if (stage == 1 && stack.PingStatus != PingState.Pending)
			{
				Debug.WriteLineM1("W", "network", "ping.failed");
				break;
			}
			if (stage == 2 && dns.State == DnsState.Succeeded)
			{
				Debug.WriteLineM1IPv4("I", "network", "dns.address.resolved", "address", dns.Address);
				Debug.WriteLine("NETWORK-PROBE: DNS address ", (ulong)dns.Address);
				if (dns.ResolvedAddress.IsUnspecified || !stack.SendUdp(udp, payload, 0, payload.Length, configuration.Gateway, 23001, now))
				{
					Debug.WriteLineM1("W", "network", "udp.send_failed");
					break;
				}
				stage = 3;
			}
			if (stage == 2 && dns.State != DnsState.Pending)
			{
				Debug.WriteLineM1("W", "network", "dns.failed", "invalid_responses", dns.InvalidResponses);
				break;
			}
			if (stage == 3 && udp.TryReceiveAddressed(received, 0, received.Length, out var length, out var source, out var port))
			{
				if (length != payload.Length || source != configuration.Gateway || port != 23001 || received[0] != payload[0] || received[1] != payload[1] || received[2] != payload[2] || received[3] != payload[3])
				{
					Debug.WriteLineM1("W", "network", "udp.echo_mismatch");
					break;
				}
				Debug.WriteLineM1("I", "network", "udp.echo.passed");
				stage = 4;
				for (var i = 0; i < 8; i++)
				{
					payload[3] = (byte)i;
					if (!stack.SendUdp(udp, payload, 0, payload.Length, configuration.Gateway, 23001, now))
					{
						Debug.WriteLineM1("W", "network", "udp.burst_send_failed");
						stage = -1;
						break;
					}
				}
			}
			while (stage == 4 && udp.TryReceiveAddressed(received, 0, received.Length, out var burstLength, out var burstSource, out var burstPort))
			{
				if (burstLength != payload.Length || burstSource != configuration.Gateway || burstPort != 23001 || received[0] != 0x4D || received[1] != 0x4F || received[2] != 0x53 || received[3] >= 8 || (echoed & (1 << received[3])) != 0)
				{
					Debug.WriteLineM1("W", "network", "udp.burst_mismatch");
					stage = -1;
					break;
				}
				echoed |= 1 << received[3];
			}
			if (stage == 4 && echoed == 0xFF)
			{
				Debug.WriteLineM1("I", "network", "udp.burst.passed", "echoed", (ulong)echoed);
				break;
			}
			if (stage < 0)
				break;
			Platform.Scheduler.Idle();
		}
		if (now >= 45000)
			Debug.WriteLineM1("W", "network", "probe.timed_out", "stage", (ulong)stage);
		var deviceStatistics = ((INetworkDevice)device.DeviceDriver).GetStatistics();
		Debug.WriteLineM1("D", "network", "metric", "name", "device_rx_packets", "value", deviceStatistics.ReceivePackets);
		Debug.WriteLineM1("D", "network", "metric", "name", "device_rx_bytes", "value", deviceStatistics.ReceiveBytes);
		Debug.WriteLineM1("D", "network", "metric", "name", "device_rx_errors", "value", deviceStatistics.ReceiveErrors);
		Debug.WriteLineM1("D", "network", "metric", "name", "device_tx_packets", "value", deviceStatistics.TransmitPackets);
		Debug.WriteLineM1("D", "network", "metric", "name", "device_tx_bytes", "value", deviceStatistics.TransmitBytes);
		Debug.WriteLineM1("D", "network", "metric", "name", "device_tx_rejected", "value", deviceStatistics.TransmitRejected);
		Debug.WriteLineM1("D", "network", "metric", "name", "ethernet_rx_packets", "value", stack.Statistics.EthernetPacketsReceived);
		Debug.WriteLineM1("D", "network", "metric", "name", "ethernet_rx_bytes", "value", stack.Statistics.EthernetBytesReceived);
		Debug.WriteLineM1("D", "network", "metric", "name", "ethernet_tx_packets", "value", stack.Statistics.EthernetPacketsSent);
		Debug.WriteLineM1("D", "network", "metric", "name", "ethernet_tx_bytes", "value", stack.Statistics.EthernetBytesSent);
		Debug.WriteLineM1("D", "network", "metric", "name", "ipv4_rx_packets", "value", stack.Statistics.IPv4PacketsReceived);
		Debug.WriteLineM1("D", "network", "metric", "name", "udp_rx_packets", "value", stack.Statistics.UdpPacketsReceived);
		Debug.WriteLineM1("D", "network", "metric", "name", "udp_no_port_drops", "value", stack.Statistics.UdpNoPortDrops);
		Debug.WriteLineM1("D", "network", "metric", "name", "ethernet_destination_drops", "value", stack.Statistics.EthernetDestinationDrops);
		Debug.WriteLineM1("D", "network", "metric", "name", "last_filtered_destination", "value", stack.Statistics.LastFilteredDestination);
		Debug.WriteLineM1("D", "network", "metric", "name", "unsupported_ether_types", "value", stack.Statistics.UnsupportedEtherTypeDrops);
		Debug.WriteLineM1("D", "network", "metric", "name", "malformed_drops", "value", stack.Statistics.MalformedDrops);
		Debug.WriteLineM1("D", "network", "metric", "name", "bad_checksum_drops", "value", stack.Statistics.BadChecksumDrops);
		Debug.WriteLineM1("D", "network", "metric", "name", "pool_in_use", "value", (ulong)stack.Pool.InUseCount);
		Debug.WriteLineM1("I", "network", "probe.complete");
		if (DeferredIrqDiagnostics.Enabled)
		{
			var stormPassed = false;
			var queued = -1;
			var allocationDelta = -1;
			for (var attempt = 0; attempt < 10000; attempt++)
			{
				stormPassed = DeferredIrqDiagnostics.RunSyntheticStorm(out queued, out allocationDelta);
				if (stormPassed || queued != -1)
					break;

				Platform.Scheduler.Yield();
			}

			for (var attempt = 0; stormPassed && attempt < 10000; attempt++)
			{
				if (DeferredIrqDiagnostics.GetDispatched(251) != 0 && DeferredIrqDiagnostics.GetDispatched(252) != 0 && DeferredIrqDiagnostics.GetDispatched(253) != 0)
					break;

				Platform.Scheduler.Yield();
			}

			var receivedFirst = DeferredIrqDiagnostics.GetReceived(251);
			var receivedSecond = DeferredIrqDiagnostics.GetReceived(252);
			var receivedThird = DeferredIrqDiagnostics.GetReceived(253);
			var dispatchedFirst = DeferredIrqDiagnostics.GetDispatched(251);
			var dispatchedSecond = DeferredIrqDiagnostics.GetDispatched(252);
			var dispatchedThird = DeferredIrqDiagnostics.GetDispatched(253);
			Debug.WriteLine("deferred_irq.synthetic_storm rounds=4096 vectors=3 queued=" + queued + " received_251=" + receivedFirst + " dispatched_251=" + dispatchedFirst +
				" received_252=" + receivedSecond + " dispatched_252=" + dispatchedSecond + " received_253=" + receivedThird + " dispatched_253=" + dispatchedThird + " allocations=" + allocationDelta);
			if (!stormPassed || receivedFirst != 4096 || receivedSecond != 4096 || receivedThird != 4096 || dispatchedFirst != 1 || dispatchedSecond != 1 || dispatchedThird != 1)
				Debug.Fatal();

			for (var slot = 0; slot < Scheduler.ProcessorSlotCount; slot++)
				Debug.WriteLine("deferred_irq.allocations slot=" + slot + " count=" + DeferredIrqDiagnostics.GetAllocations(slot));
			for (var vector = 32; vector < 48; vector++)
				Debug.WriteLine("deferred_irq.vector vector=" + vector + " received=" + DeferredIrqDiagnostics.GetReceived(vector) + " dispatched=" + DeferredIrqDiagnostics.GetDispatched(vector));

			if (Platform.GetPlatformArchitecture() == Mosa.DeviceSystem.Misc.PlatformArchitecture.X64)
			{
				for (var slot = 0; slot < Scheduler.ProcessorSlotCount; slot++)
				{
					Debug.WriteLine("pic.spurious slot=" + slot + " count=" + DeferredIrqDiagnostics.GetSpurious(slot));
					for (var vector = 32; vector < 48; vector++)
					{
						if (!DeferredIrqDiagnostics.TryGetPicSnapshot(slot, vector, out var delivered, out var masterEoi, out var slaveEoi))
							Debug.Fatal();

						Debug.WriteLine("pic.vector slot=" + slot + " vector=" + vector + " delivered=" + delivered +
							" master_eoi=" + masterEoi + " slave_eoi=" + slaveEoi);
					}
				}
			}
		}

		Debug.WriteLine("NETWORK-PROBE: done");
		for (; ; )
			Platform.Scheduler.Idle();
	}

	private static void LogArp(ArpMessage message)
	{
		Debug.WriteLineM1("D", "network", "arp.received", "operation", message.Operation == Arp.Request ? "request" : "reply");
		Debug.WriteLineM1IPv4("D", "network", "arp.sender", "ipv4", message.SenderProtocol);
		Debug.WriteLineM1("D", "network", "arp.sender", "mac", message.SenderHardware.Value);
		Debug.WriteLineM1IPv4("D", "network", "arp.target", "ipv4", message.TargetProtocol);
		Debug.WriteLineM1("D", "network", "arp.target", "mac", message.TargetHardware.Value);
	}
}
