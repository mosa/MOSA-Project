// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Network;
using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class DnsResolverTests
{
	private sealed class Device : INetworkDevice
	{
		public byte[] MACAddress { get; } = { 0x52, 0x54, 0, 0x12, 0x34, 0x56 };
		public readonly byte[] Incoming = new byte[2048];
		public int IncomingLength;
		public int Sends;
		public NetworkDeviceStatistics GetStatistics() => default;
		public bool SendPacket(byte[] packet) => SendPacket(packet, 0, (uint)packet.Length);
		public bool SendPacket(byte[] packet, uint offset, uint length) { Sends++; return true; }
		public int ReceivePacket(byte[] packet)
		{
			var length = IncomingLength;
			for (var i = 0; i < length; i++) packet[i] = Incoming[i];
			IncomingLength = 0;
			return length;
		}
	}

	private sealed class TimerTarget : INetworkTimerTarget
	{
		public void OnNetworkTimer(ulong nowMilliseconds) { }
	}

	private static void QueueResponse(Device device)
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(DnsWire.TryAppendQuery(packet, 0x1234, "example.com"));
		var b = packet.Buffer;
		var start = packet.Offset;
		b[start + 2] = 0x81;
		b[start + 3] = 0x80;
		b[start + 7] = 1;
		var offset = start + packet.Length;
		Assert.True(packet.TryAppend(16));
		var answer = new byte[] { 0xC0, 12, 0, 1, 0, 1, 0, 0, 0, 1, 0, 4, 1, 2, 3, 4 };
		for (var i = 0; i < answer.Length; i++) b[offset + i] = answer[i];
		Assert.True(Udp.TryPrepend(packet, 53, 4000, 0x0A000203, 0x0A00020F));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000203, 0x0A00020F, Udp.Protocol, 64, 1));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(new MacAddress(0x525400123456), new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++) device.Incoming[i] = b[packet.Offset + i];
		device.IncomingLength = packet.Length;
	}

	[Fact]
	public void ResolveCachesAndExpiresARecord()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var dns = new DnsResolver(stack, 4000);
		Assert.True(dns.Start("example.com", 0x0A000203, 0x1234, 0, 5000));
		Assert.Equal(DnsState.Pending, dns.State);
		QueueResponse(device);
		stack.Poll(1);
		dns.Tick(1);
		Assert.Equal(DnsState.Succeeded, dns.State);
		Assert.Equal(0x01020304u, dns.Address);
		var sends = device.Sends;
		Assert.True(dns.Start("example.com", 0x0A000203, 0x5678, 2, 5000));
		Assert.Equal(DnsState.Succeeded, dns.State);
		Assert.Equal(sends, device.Sends);
		Assert.True(dns.Start("example.com", 0x0A000203, 0x5678, 1001, 10));
		Assert.Equal(DnsState.Pending, dns.State);
		dns.Tick(1011);
		Assert.Equal(DnsState.TimedOut, dns.State);
		stack.Tick(4001);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void StackPollAndTimerDriveResponsesAndTimeouts()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var dns = new DnsResolver(stack, 4000);
		Assert.True(dns.Start("example.com", 0x0A000203, 0x1234, 0, 10));
		QueueResponse(device);
		stack.Poll(1);
		Assert.Equal(DnsState.Succeeded, dns.State);
		Assert.Equal(0, stack.Timers.Count);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
		Assert.True(dns.Start("other.example", 0x0A000203, 0x1235, 2, 10));
		stack.Tick(11);
		Assert.Equal(DnsState.Pending, dns.State);
		stack.Tick(12);
		Assert.Equal(DnsState.TimedOut, dns.State);
		Assert.Equal(0, stack.Timers.Count);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void ArpReplyAtDnsDeadlineDoesNotSendExpiredQuery()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var dns = new DnsResolver(stack, 4000);
		Assert.True(dns.Start("example.com", 0x0A000203, 0x1234, 0, 10));
		Assert.Equal(1, stack.Pool.InUseCount);
		var sends = device.Sends;
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		var remote = new MacAddress(0x525400ABCDEF);
		var local = new MacAddress(0x525400123456);
		Assert.True(Arp.TryAppend(packet, new ArpMessage(Arp.Reply, remote, 0x0A000203, local, 0x0A00020F)));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(local, remote, Ethernet.ArpType)));
		System.Array.Copy(packet.Buffer, packet.Offset, device.Incoming, 0, packet.Length);
		device.IncomingLength = packet.Length;
		Assert.True(stack.Poll(10));
		Assert.Equal(sends, device.Sends);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
		stack.Tick(10);
		Assert.Equal(DnsState.TimedOut, dns.State);
		Assert.Equal(1ul, stack.Statistics.PendingDrops);
	}

	[Fact]
	public void TimerExhaustionFailsBeforeSendingQuery()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var dns = new DnsResolver(stack, 4000);
		for (var i = 0; i < stack.Timers.Capacity; i++)
			Assert.True(stack.Timers.Schedule(new TimerTarget(), 0, 100));
		var sends = device.Sends;
		Assert.False(dns.Start("example.com", 0x0A000203, 0x1234, 0, 10));
		Assert.Equal(DnsState.Failed, dns.State);
		Assert.Equal(1ul, dns.TimerFailures);
		Assert.Equal(sends, device.Sends);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void ReplyAtDeadlineDoesNotCompleteQuery()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var dns = new DnsResolver(stack, 4000);
		Assert.True(dns.Start("example.com", 0x0A000203, 0x1234, 0, 10));
		QueueResponse(device);
		stack.Poll(10);
		dns.Tick(10);
		Assert.Equal(DnsState.TimedOut, dns.State);
		Assert.Equal(1ul, dns.InvalidResponses);
		stack.Tick(3000);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}
}
