// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Network;
using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

[Collection(NetworkAllocationCollection.Name)]
public class DhcpClientTests
{
	private sealed class Device : INetworkDevice
	{
		public byte[] MACAddress { get; } = { 0x52, 0x54, 0, 0x12, 0x34, 0x56 };
		public byte[] Sent = new byte[2048];
		public byte[] Incoming = new byte[2048];
		public int SentLength;
		public int IncomingLength;
		public int Count;
		public NetworkDeviceStatistics GetStatistics() => default;
		public bool SendPacket(byte[] packet) => SendPacket(packet, 0, (uint)packet.Length);
		public bool SendPacket(byte[] packet, uint offset, uint length)
		{
			for (var i = 0; i < length; i++) Sent[i] = packet[offset + i];
			SentLength = (int)length;
			Count++;
			return true;
		}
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

	private static void Reply(Device device, byte type, uint xid = 0x12345678)
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(274));
		var b = packet.Buffer;
		var p = packet.Offset;
		b[p] = 2; b[p + 1] = 1; b[p + 2] = 6;
		b[p + 4] = (byte)(xid >> 24); b[p + 5] = (byte)(xid >> 16); b[p + 6] = (byte)(xid >> 8); b[p + 7] = (byte)xid;
		b[p + 16] = 10; b[p + 18] = 2; b[p + 19] = 15;
		for (var i = 0; i < 6; i++) b[p + 28 + i] = device.MACAddress[i];
		b[p + 236] = 0x63; b[p + 237] = 0x82; b[p + 238] = 0x53; b[p + 239] = 0x63;
		var options = new byte[] { 53, 1, type, 54, 4, 10, 0, 2, 2, 1, 4, 255, 255, 255, 0, 3, 4, 10, 0, 2, 2, 6, 4, 10, 0, 2, 3, 51, 4, 0, 0, 0, 120, 255 };
		for (var i = 0; i < options.Length; i++) b[p + 240 + i] = options[i];
		Assert.True(Udp.TryPrepend(packet, 67, 68, 0x0A000202, 0xFFFFFFFF));
		Assert.True(IPv4.TryPrepend(packet, 0x0A000202, 0xFFFFFFFF, Udp.Protocol, 64, 1));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(MacAddress.Broadcast, new MacAddress(0x525400ABCDEF), Ethernet.IPv4Type)));
		for (var i = 0; i < packet.Length; i++) device.Incoming[i] = b[packet.Offset + i];
		device.IncomingLength = packet.Length;
	}

	[Fact]
	public void DiscoverOfferRequestAckAndRenew()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		var client = new DhcpClient(stack);
		client.Start(0x12345678, 0);
		Assert.Equal(DhcpState.Selecting, client.State);
		Assert.Equal(1, device.Count);
		Assert.Equal(1, device.Sent[14 + 20 + 8 + 242]);
		Reply(device, 2, 0x11111111);
		stack.Poll(1);
		client.Tick(1);
		Assert.Equal(1ul, client.InvalidReplies);
		Assert.Equal(DhcpState.Selecting, client.State);
		Reply(device, 2);
		stack.Poll(2);
		client.Tick(2);
		Assert.Equal(DhcpState.Requesting, client.State);
		Assert.Equal(3, device.Sent[14 + 20 + 8 + 242]);
		Reply(device, 5);
		stack.Poll(3);
		client.Tick(3);
		Assert.Equal(DhcpState.Bound, client.State);
		Assert.Equal(0x0A00020Fu, client.Address);
		Assert.Equal(0xFFFFFF00u, client.Mask);
		Assert.Equal(0x0A000202u, client.Gateway);
		Assert.Equal(0x0A000203u, client.Dns);
		client.Tick(60003);
		Assert.Equal(DhcpState.Renewing, client.State);
		Assert.Equal(3, device.Sent[14 + 20 + 8 + 242]);
		Reply(device, 5);
		stack.Poll(60004);
		client.Tick(60004);
		Assert.Equal(DhcpState.Bound, client.State);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void StackPollingAndTimersDriveAcquisitionRetryAndRenewal()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		var client = new DhcpClient(stack);
		client.Start(0x12345678, 0);
		stack.Tick(3999);
		Assert.Equal(1, device.Count);
		stack.Tick(4000);
		Assert.Equal(2, device.Count);
		Reply(device, 2);
		stack.Poll(4001);
		Assert.Equal(DhcpState.Requesting, client.State);
		Reply(device, 5);
		stack.Poll(4002);
		Assert.Equal(DhcpState.Bound, client.State);
		stack.Tick(64001);
		Assert.Equal(DhcpState.Bound, client.State);
		stack.Tick(64002);
		Assert.Equal(DhcpState.Renewing, client.State);
		stack.Tick(124002);
		Assert.Equal(DhcpState.Fallback, client.State);
		Assert.Equal(0, stack.Timers.Count);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void TimerExhaustionUsesStaticFallbackWithoutSendingDiscover()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		var client = new DhcpClient(stack, 0x0A000210, 0xFFFFFF00);
		for (var i = 0; i < stack.Timers.Capacity; i++)
			Assert.True(stack.Timers.Schedule(new TimerTarget(), 0, 100));
		client.Start(1, 0);
		Assert.Equal(DhcpState.Fallback, client.State);
		Assert.Equal(0x0A000210u, client.Address);
		Assert.Equal(1ul, client.TimerFailures);
		Assert.Equal(1, device.Count);
		Assert.Equal(0x0806, (device.Sent[12] << 8) | device.Sent[13]);
	}

	[Fact]
	public void ScriptedDhcpExchangesDoNotAllocateAfterInitialization()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		var client = new DhcpClient(stack);
		Reply(device, 2);
		var length = device.IncomingLength;
		var offer = new byte[length];
		System.Array.Copy(device.Incoming, offer, length);
		Reply(device, 5);
		var ack = new byte[length];
		System.Array.Copy(device.Incoming, ack, length);
		var allBound = true;
		for (var i = 0; i < 10; i++)
			allBound &= Exchange(device, stack, client, offer, ack, length, (ulong)i * 10);
		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < 1000; i++)
			allBound &= Exchange(device, stack, client, offer, ack, length, 100 + (ulong)i * 10);
		var after = System.GC.GetAllocatedBytesForCurrentThread();
		Assert.True(allBound);
		Assert.Equal(before, after);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	private static bool Exchange(Device device, NetworkStack stack, DhcpClient client, byte[] offer, byte[] ack, int length, ulong now)
	{
		client.Start(0x12345678, now);
		System.Array.Copy(offer, device.Incoming, length);
		device.IncomingLength = length;
		stack.Poll(now + 1);
		System.Array.Copy(ack, device.Incoming, length);
		device.IncomingLength = length;
		stack.Poll(now + 2);
		stack.Tick(now + 3);
		return client.State == DhcpState.Bound && stack.Pool.InUseCount == 0;
	}

	[Fact]
	public void AcquisitionTimeoutAppliesStaticFallback()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		var client = new DhcpClient(stack, 0x0A00020F, 0xFFFFFF00, 0x0A000202, 0x0A000203);
		client.Start(1, 0);
		client.Tick(20000);
		Assert.Equal(DhcpState.Fallback, client.State);
		Assert.Equal(0x0A00020Fu, client.Address);
		Assert.Equal(0x0A000203u, client.Dns);
	}

	[Fact]
	public void OfferAtAcquisitionDeadlineDoesNotPreventFallback()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		var client = new DhcpClient(stack, 0x0A000210, 0xFFFFFF00, 0x0A000202, 0x0A000203);
		client.Start(0x12345678, 0);
		Reply(device, 2);
		stack.Poll(20000);
		client.Tick(20000);
		Assert.Equal(DhcpState.Fallback, client.State);
		Assert.Equal(0x0A000210u, client.Address);
		Assert.Equal(1ul, client.InvalidReplies);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}

	[Fact]
	public void RenewalAckAtLeaseExpiryDoesNotReviveLease()
	{
		var device = new Device();
		var stack = new NetworkStack(device);
		var client = new DhcpClient(stack, 0x0A000210, 0xFFFFFF00, 0x0A000202, 0x0A000203);
		client.Start(0x12345678, 0);
		Reply(device, 2);
		stack.Poll(1);
		client.Tick(1);
		Reply(device, 5);
		stack.Poll(2);
		client.Tick(2);
		client.Tick(60002);
		Assert.Equal(DhcpState.Renewing, client.State);
		Reply(device, 5);
		stack.Poll(120002);
		client.Tick(120002);
		Assert.Equal(DhcpState.Fallback, client.State);
		Assert.Equal(0x0A000210u, client.Address);
		Assert.Equal(1ul, client.InvalidReplies);
		Assert.Equal(stack.Pool.Capacity, stack.Pool.FreeCount);
	}
}
