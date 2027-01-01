// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Network;
using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

[Collection(NetworkAllocationCollection.Name)]
public class NetworkStackTests
{
	private sealed class FakeDevice : INetworkDevice
	{
		public byte[] MACAddress { get; } = { 0x52, 0x54, 0, 0x12, 0x34, 0x56 };
		public readonly byte[] Incoming = new byte[2048];
		public readonly byte[] Sent = new byte[2048];
		public int IncomingLength;
		public int SentLength;
		public int SendCount;
		public int ReportedLength = int.MinValue;
		public bool AcceptSend = true;

		public NetworkDeviceStatistics GetStatistics() => default;
		public bool SendPacket(byte[] packet) => SendPacket(packet, 0, (uint)packet.Length);
		public bool SendPacket(byte[] packet, uint offset, uint length)
		{
			for (var i = 0; i < length; i++)
				Sent[i] = packet[offset + i];
			SentLength = (int)length;
			SendCount++;
			return AcceptSend;
		}

		public int ReceivePacket(byte[] packet)
		{
			var length = IncomingLength;
			for (var i = 0; i < length; i++)
				packet[i] = Incoming[i];
			IncomingLength = 0;
			var result = ReportedLength == int.MinValue ? length : ReportedLength;
			ReportedLength = int.MinValue;
			return result;
		}
	}

	private static void QueueArp(FakeDevice device, ushort operation, uint targetAddress)
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		var sender = new MacAddress(0x525400ABCDEF);
		var local = new MacAddress(0x525400123456);
		Assert.True(Arp.TryAppend(packet, new ArpMessage(operation, sender, 0x0A000202, local, targetAddress)));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(local, sender, Ethernet.ArpType)));
		for (var i = 0; i < packet.Length; i++)
			device.Incoming[i] = packet.Buffer[packet.Offset + i];
		device.IncomingLength = packet.Length;
	}

	[Fact]
	public void ArpObserverSeesValidPacketsNotAddressedToThisHost()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		var observed = 0;
		var observedMessage = default(ArpMessage);
		stack.ArpObserver = message =>
		{
			observed++;
			observedMessage = message;
		};

		QueueArp(device, Arp.Request, 0x0A00020F);
		Assert.True(stack.Poll(1));

		Assert.Equal(1, observed);
		Assert.Equal(Arp.Request, observedMessage.Operation);
		Assert.Equal(0x0A000202u, observedMessage.SenderProtocol);
		Assert.Equal(0x0A00020Fu, observedMessage.TargetProtocol);
		Assert.Equal(0, device.SendCount);
	}

	[Fact]
	public void ArpRequestGetsReplyAndPendingPacketFlushes()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device, 3);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		Assert.Equal(1, device.SendCount);
		var packet = stack.Pool.Rent();
		Assert.True(packet.TryAppend(20));
		Assert.True(stack.SendIPv4(packet, 0x08080808, 0));
		Assert.Equal(1, stack.Pool.InUseCount);
		Assert.Equal(2, device.SendCount);
		QueueArp(device, Arp.Reply, 0x0A00020F);
		Assert.True(stack.Poll(1));
		Assert.Equal(3, device.SendCount);
		Assert.Equal(0, stack.Pool.InUseCount);
		Assert.True(Ethernet.TryParse(device.Sent, 0, device.SentLength, out var ethernet));
		Assert.Equal(Ethernet.IPv4Type, ethernet.EtherType);
		Assert.Equal(0x525400ABCDEFul, ethernet.Destination.Value);
		QueueArp(device, Arp.Request, 0x0A00020F);
		Assert.True(stack.Poll(2));
		Assert.True(Arp.TryParse(device.Sent, 14, device.SentLength - 14, out var reply));
		Assert.Equal(Arp.Reply, reply.Operation);
		Assert.Equal(0x0A00020Fu, reply.SenderProtocol);
		Assert.Equal(0x0A000202u, reply.TargetProtocol);
	}

	[Fact]
	public void PendingPacketsTimeOutAndReturnToPool()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device, 2, 1, 1);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var packet = stack.Pool.Rent();
		Assert.True(stack.SendIPv4(packet, 0x08080808, 10));
		var other = stack.Pool.Rent();
		Assert.False(stack.SendIPv4(other, 0x08080808, 10));
		stack.Tick(1010);
		Assert.Equal(3, device.SendCount);
		stack.Tick(3010);
		Assert.Equal(2, stack.Pool.FreeCount);
		Assert.Equal(2ul, stack.Statistics.PendingDrops);
	}

	[Fact]
	public void ArpReplyAtDeadlineDropsExpiredPacketsBeforeTimerTick()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device, 3);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		Assert.True(stack.SendIPv4(stack.Pool.Rent(), 0x08080808, 10));
		var sent = device.SendCount;
		QueueArp(device, Arp.Reply, 0x0A00020F);
		Assert.True(stack.Poll(3010));
		Assert.Equal(sent, device.SendCount);
		Assert.Equal(1ul, stack.Statistics.PendingDrops);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void ArpReplyAtPingDeadlineDoesNotSendExpiredPing()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device, 3);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		Assert.True(stack.BeginPing(0x0A000202, 7, 42, 0, 100));
		var sent = device.SendCount;
		QueueArp(device, Arp.Reply, 0x0A00020F);
		Assert.True(stack.Poll(100));
		Assert.Equal(sent, device.SendCount);
		Assert.Equal(PingState.TimedOut, stack.PingStatus);
		Assert.Equal(1ul, stack.Statistics.PendingDrops);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void IcmpRequestProducesEchoReply()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		QueueArp(device, Arp.Reply, 0x0A00020F);
		Assert.True(stack.Poll(0));
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(2));
		packet.Buffer[packet.Offset] = 0xAB;
		packet.Buffer[packet.Offset + 1] = 0xCD;
		Assert.True(Icmp.TryPrependEcho(packet, Icmp.EchoRequest, 0x1234, 1));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000202, 0x0A00020F, Icmp.Protocol, 64, 77));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(new MacAddress(0x525400123456), new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++)
			device.Incoming[i] = packet.Buffer[packet.Offset + i];
		device.IncomingLength = packet.Length;
		Assert.True(stack.Poll(1));
		Assert.Equal(IPv4ParseResult.Success, IPv4.Parse(device.Sent, 14, device.SentLength - 14, out var ip));
		Assert.Equal(0x0A000202u, ip.Destination);
		Assert.Equal(IcmpParseResult.Success, Icmp.ParseEcho(device.Sent, 14 + ip.HeaderLength, ip.TotalLength - ip.HeaderLength, out var echo));
		Assert.Equal(Icmp.EchoReply, echo.Type);
		Assert.Equal(0x1234, echo.Identifier);
		Assert.Equal(1, echo.Sequence);
		Assert.Equal(1ul, stack.Statistics.IcmpPacketsQueued);
		Assert.Equal(1ul, stack.Statistics.IcmpPacketsReceived);
		Assert.Equal(10ul, stack.Statistics.IcmpBytesReceived);
		Assert.Equal(1ul, stack.Statistics.IcmpPacketsSent);
		Assert.Equal(10ul, stack.Statistics.IcmpBytesSent);
		Assert.Equal(1ul, stack.Statistics.IPv4PacketsSent);
		Assert.Equal(30ul, stack.Statistics.IPv4BytesSent);
		Assert.Equal(28ul, stack.Statistics.ArpBytesReceived);
		Assert.Equal(28ul, stack.Statistics.ArpBytesSent);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);

		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 1000; i++)
		{
			device.IncomingLength = packet.Length;
			stack.Poll(1);
		}
		var after = System.GC.GetAllocatedBytesForCurrentThread();
		Assert.Equal(before, after);
		Assert.Equal(1001ul, stack.Statistics.IcmpPacketsQueued);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void PingMatchesReplyAndCancelsUnresolvedTimeout()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device, 3);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		Assert.True(stack.BeginPing(0x0A000202, 7, 42, 0, 100));
		Assert.False(stack.BeginPing(0x0A000202, 7, 43, 0, 100));
		Assert.Equal(1, stack.Pool.InUseCount);
		stack.Tick(100);
		Assert.Equal(PingState.TimedOut, stack.PingStatus);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
		QueueArp(device, Arp.Reply, 0x0A00020F);
		stack.Poll(101);
		Assert.True(stack.BeginPing(0x0A000202, 7, 43, 102, 100));
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(Icmp.TryPrependEcho(packet, Icmp.EchoReply, 7, 42));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000202, 0x0A00020F, Icmp.Protocol, 64, 1));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(new MacAddress(0x525400123456), new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++) device.Incoming[i] = packet.Buffer[packet.Offset + i];
		device.IncomingLength = packet.Length;
		stack.Poll(103);
		Assert.Equal(PingState.Pending, stack.PingStatus);
		Assert.True(pool.Return(packet));
		packet = pool.Rent();
		Assert.True(Icmp.TryPrependEcho(packet, Icmp.EchoReply, 7, 43));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000202, 0x0A00020F, Icmp.Protocol, 64, 2));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(new MacAddress(0x525400123456), new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++) device.Incoming[i] = packet.Buffer[packet.Offset + i];
		device.IncomingLength = packet.Length;
		stack.Poll(104);
		Assert.Equal(PingState.Succeeded, stack.PingStatus);
		Assert.Equal(2ul, stack.PingRoundTripMilliseconds);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void UdpDemuxQueuesDatagramsAndCountsOverflow()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device, 3);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var port = stack.BindUdp(4000, 1);
		Assert.True(port.IsBound);
		Assert.False(stack.BindUdp(4000, 2).IsBound);
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(3));
		packet.Buffer[packet.Offset] = 1;
		packet.Buffer[packet.Offset + 1] = 2;
		packet.Buffer[packet.Offset + 2] = 3;
		Assert.True(Udp.TryPrepend(packet, 123, 4000, 0x0A000202, 0x0A00020F));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000202, 0x0A00020F, Udp.Protocol, 64, 1));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(new MacAddress(0x525400123456), new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++)
			device.Incoming[i] = packet.Buffer[packet.Offset + i];
		device.IncomingLength = packet.Length;
		Assert.True(stack.Poll(1));
		device.IncomingLength = packet.Length;
		Assert.True(stack.Poll(2));
		Assert.Equal(1ul, stack.Statistics.UdpQueueDrops);
		var output = new byte[3];
		Assert.False(port.TryReceive(output, 0, 2, out _, out _, out _));
		Assert.True(port.TryReceive(output, 0, 3, out var length, out var source, out var sourcePort));
		Assert.Equal(3, length);
		Assert.Equal(0x0A000202u, source);
		Assert.Equal(123, sourcePort);
		Assert.Equal(new byte[] { 1, 2, 3 }, output);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
		var allReceived = true;
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 1000; i++)
		{
			device.IncomingLength = packet.Length;
			stack.Poll(3);
			allReceived &= port.TryReceive(output, 0, output.Length, out _, out _, out _);
		}
		var after = System.GC.GetAllocatedBytesForCurrentThread();
		Assert.True(allReceived);
		Assert.Equal(before, after);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
		Assert.True(stack.UnbindUdp(port));
		Assert.False(stack.UnbindUdp(port));
	}

	[Fact]
	public void UdpCountersDistinguishPendingSuccessfulAndRejectedSends()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var port = stack.BindUdp(4000, 1);
		var data = new byte[] { 1, 2, 3 };
		Assert.True(stack.SendUdp(port, data, 0, data.Length, 0x08080808, 53, 0));
		Assert.Equal(1ul, stack.Statistics.UdpPacketsQueued);
		Assert.Equal(0ul, stack.Statistics.UdpPacketsSent);
		QueueArp(device, Arp.Reply, 0x0A00020F);
		stack.Poll(1);
		Assert.Equal(1ul, stack.Statistics.UdpPacketsSent);
		Assert.Equal(11ul, stack.Statistics.UdpBytesSent);
		Assert.Equal(1ul, stack.Statistics.IPv4PacketsSent);
		Assert.Equal(31ul, stack.Statistics.IPv4BytesSent);
		device.AcceptSend = false;
		Assert.False(stack.SendUdp(port, data, 0, data.Length, 0x08080808, 53, 2));
		Assert.Equal(1ul, stack.Statistics.UdpPacketsSent);
		Assert.Equal(1ul, stack.Statistics.DeviceTransmitDrops);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void UdpBindingReusesSlotsWithoutAllocatingOrRevivingStaleHandles()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		var otherStack = new NetworkStack(device);
		Assert.False(stack.BindUdp(4000, NetworkStack.MaximumUdpReceiveCapacity + 1).IsBound);
		var old = stack.BindUdp(4000, 1);
		Assert.True(old.IsBound);
		Assert.False(otherStack.UnbindUdp(old));
		Assert.True(stack.UnbindUdp(old));
		var current = stack.BindUdp(4000, 2);
		Assert.True(current.IsBound);
		Assert.False(old.IsBound);
		Assert.False(stack.UnbindUdp(old));
		Assert.False(old.TryReceive(new byte[1], 0, 1, out _, out _, out _));
		Assert.False(stack.SendUdp(old, new byte[1], 0, 1, 0xFFFFFFFF, 1, 0));
		Assert.False(otherStack.SendUdp(current, new byte[1], 0, 1, 0xFFFFFFFF, 1, 0));
		Assert.True(stack.UnbindUdp(current));
		var allBoundAndUnbound = true;
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 1000; i++)
		{
			var binding = stack.BindUdp(4000, 2);
			allBoundAndUnbound &= binding.IsBound && stack.UnbindUdp(binding);
		}
		var after = System.GC.GetAllocatedBytesForCurrentThread();
		Assert.True(allBoundAndUnbound);
		Assert.Equal(before, after);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void TruncatedArpAndInvalidDriverLengthsAreDropped()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		QueueArp(device, Arp.Reply, 0x0A00020F);
		for (var length = 1; length < Ethernet.HeaderSize + Arp.MessageSize; length++)
		{
			device.IncomingLength = length;
			Assert.True(stack.Poll(0));
		}
		device.ReportedLength = -1;
		Assert.True(stack.Poll(0));
		device.ReportedLength = PacketPool.BufferSize + 1;
		Assert.True(stack.Poll(0));
		Assert.Equal((ulong)(Ethernet.HeaderSize + Arp.MessageSize + 1), stack.Statistics.MalformedDrops);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Theory]
	[InlineData(Icmp.Protocol)]
	[InlineData(Udp.Protocol)]
	public void TruncatedTransportHeadersAreDroppedAndCounted(byte protocol)
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(7));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000202, 0x0A00020F, protocol, 64, 1));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(new MacAddress(0x525400123456), new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++)
			device.Incoming[i] = packet.Buffer[packet.Offset + i];
		device.IncomingLength = packet.Length;
		Assert.True(stack.Poll(0));
		Assert.Equal(1ul, stack.Statistics.MalformedDrops);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void FragmentedAndBadChecksumIpv4FramesAreDroppedAndCounted()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		stack.Configure(0x0A00020F, 0xFFFFFF00, 0x0A000202);
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(Icmp.TryPrependEcho(packet, Icmp.EchoRequest, 1, 1));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000202, 0x0A00020F, Icmp.Protocol, 64, 1));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(new MacAddress(0x525400123456), new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++)
			device.Incoming[i] = packet.Buffer[packet.Offset + i];
		device.Incoming[Ethernet.HeaderSize + 8] ^= 1;
		device.IncomingLength = packet.Length;
		Assert.True(stack.Poll(0));
		Assert.Equal(1ul, stack.Statistics.BadChecksumDrops);
		device.Incoming[Ethernet.HeaderSize + 8] ^= 1;
		device.Incoming[Ethernet.HeaderSize + 6] = 0x20;
		device.Incoming[Ethernet.HeaderSize + 10] = 0;
		device.Incoming[Ethernet.HeaderSize + 11] = 0;
		Assert.True(InternetChecksum.TryCompute(device.Incoming, Ethernet.HeaderSize, IPv4.MinimumHeaderSize, out var checksum));
		device.Incoming[Ethernet.HeaderSize + 10] = (byte)(checksum >> 8);
		device.Incoming[Ethernet.HeaderSize + 11] = (byte)checksum;
		device.IncomingLength = packet.Length;
		Assert.True(stack.Poll(0));
		Assert.Equal(1ul, stack.Statistics.FragmentDrops);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void MalformedFramesAreCountedWithoutAllocation()
	{
		var device = new FakeDevice();
		var stack = new NetworkStack(device);
		device.IncomingLength = 3;
		stack.Poll(0);
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 1000; i++)
		{
			device.IncomingLength = 3;
			stack.Poll((ulong)i);
		}
		var after = System.GC.GetAllocatedBytesForCurrentThread();
		Assert.Equal(before, after);
		Assert.Equal(1001ul, stack.Statistics.MalformedDrops);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}
}
