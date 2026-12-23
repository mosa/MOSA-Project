// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Network;
using Mosa.Network.API;

namespace Mosa.Network;

internal interface IPendingNetworkPacketOwner
{
	bool IsPendingPacketValid(ulong nowMilliseconds);
}

public enum PingState
{
	Idle,
	Pending,
	Succeeded,
	TimedOut,
	Failed
}

/// <summary>Single-owner polling core. Time values are monotonic milliseconds supplied by the caller.</summary>
public sealed class NetworkStack
{
	private const ulong ArpLifetime = 60000;
	private const ulong ArpTimeout = 3000;
	private const ulong ArpRetryInterval = 1000;
	public const int MaximumUdpReceiveCapacity = 16;
	private readonly INetworkDevice device;
	private readonly byte[] receiveBuffer = new byte[PacketPool.BufferSize];
	private readonly CacheEntry[] cache;
	private readonly PendingEntry[] pending;
	private readonly UdpPortSlot[] udpPorts = new UdpPortSlot[16];
	private readonly MacAddress localMac;
	private uint address;
	private uint mask;
	private uint gateway;
	private ushort nextIdentification;
	private uint pingDestination;
	private ushort pingIdentifier;
	private ushort pingSequence;
	private ulong pingStarted;
	private ulong pingTimeout;
	private Packet pendingPingPacket;

	private struct CacheEntry
	{
		public bool Used;
		public uint Address;
		public MacAddress Hardware;
		public ulong Updated;
	}

	private struct PendingEntry
	{
		public Packet Packet;
		public IPendingNetworkPacketOwner Owner;
		public uint NextHop;
		public ulong Started;
		public ulong LastRequest;
	}

	public PacketPool Pool { get; }
	public TimerList Timers { get; } = new TimerList(16);
	public NetworkStatistics Statistics { get; } = new NetworkStatistics();

	/// <summary>Observes valid ARP frames during <see cref="Poll"/> on the stack's owner thread.</summary>
	public Action<ArpMessage> ArpObserver { get; set; }

	public PingState PingStatus { get; private set; }
	public ulong PingRoundTripMilliseconds { get; private set; }
	internal MacAddress LocalMac => localMac;

	public NetworkStack(INetworkDevice device, int packetCount = 32, int cacheSize = 16, int pendingSize = 8)
	{
		if (device == null)
			throw new ArgumentNullException(nameof(device));
		if (cacheSize <= 0 || pendingSize <= 0)
			throw new ArgumentOutOfRangeException();
		if (!MacAddress.TryRead(device.MACAddress, 0, out localMac) || device.MACAddress.Length != 6)
			throw new ArgumentException("Network device must supply a six-byte MAC address", nameof(device));
		this.device = device;
		Pool = new PacketPool(packetCount);
		cache = new CacheEntry[cacheSize];
		pending = new PendingEntry[pendingSize];
		for (var i = 0; i < udpPorts.Length; i++)
			udpPorts[i] = new UdpPortSlot(this, MaximumUdpReceiveCapacity);
	}

	/// <summary>Applies an address-family-neutral configuration at the IPv4 boundary.</summary>
	public void Configure(NetworkConfiguration configuration)
	{
		if (!configuration.IsConfigured)
		{
			Configure(0, 0, 0);
			return;
		}
		if (!configuration.Address.TryGetIPv4(out var ip) || !configuration.SubnetMask.TryGetIPv4(out var subnet)
			|| (!configuration.Gateway.IsUnspecified && configuration.Gateway.Family != NetworkAddressFamily.IPv4))
			throw new ArgumentException("Configuration must use IPv4", nameof(configuration));
		configuration.Gateway.TryGetIPv4(out var nextHop);
		Configure(ip, subnet, nextHop);
	}

	/// <summary>Changes IPv4 configuration and sends a gratuitous ARP request for a nonzero address.</summary>
	public void Configure(uint address, uint mask, uint gateway)
	{
		if (PingStatus == PingState.Pending)
			PingStatus = PingState.Failed;
		for (var i = 0; i < cache.Length; i++)
			cache[i].Used = false;
		for (var i = 0; i < pending.Length; i++)
		{
			if (pending[i].Packet != null)
			{
				if (pending[i].Packet == pendingPingPacket)
					pendingPingPacket = null;
				Pool.Return(pending[i].Packet);
				pending[i].Packet = null;
				pending[i].Owner = null;
				Statistics.PendingDrops++;
			}
		}
		this.address = address;
		this.mask = mask;
		this.gateway = gateway;
		if (address != 0)
			SendArp(Arp.Request, MacAddress.Broadcast, default, address);
	}

	/// <summary>Polls one frame. A return value of false means no frame was available.</summary>
	public bool Poll(ulong nowMilliseconds)
	{
		var length = device.ReceivePacket(receiveBuffer);
		if (length == 0)
			return false;
		if (length < 0 || length > receiveBuffer.Length || !Ethernet.TryParse(receiveBuffer, 0, length, out var ethernet))
		{
			Statistics.MalformedDrops++;
			return true;
		}
		Statistics.EthernetPacketsReceived++;
		Statistics.EthernetBytesReceived += (uint)length;
		if (!ethernet.Destination.Matches(localMac) && !ethernet.Destination.IsBroadcast)
		{
			Statistics.EthernetDestinationDrops++;
			Statistics.LastFilteredDestination = ethernet.Destination.Value;
			return true;
		}
		if (ethernet.EtherType == Ethernet.IPv4Type)
		{
			ReceiveIPv4(length - Ethernet.HeaderSize, nowMilliseconds);
			return true;
		}
		if (ethernet.EtherType != Ethernet.ArpType)
		{
			Statistics.UnsupportedEtherTypeDrops++;
			return true;
		}
		if (!Arp.TryParse(receiveBuffer, Ethernet.HeaderSize, length - Ethernet.HeaderSize, out var message))
		{
			Statistics.MalformedDrops++;
			return true;
		}
		Statistics.ArpPacketsReceived++;
		Statistics.ArpBytesReceived += Arp.MessageSize;
		if (!message.SenderHardware.Matches(ethernet.Source) || message.SenderHardware.IsMulticast || message.SenderHardware.IsZero)
		{
			Statistics.MalformedDrops++;
			return true;
		}
		ArpObserver?.Invoke(message);
		if (address == 0 || message.TargetProtocol != address)
			return true;
		if (message.SenderProtocol != 0)
		{
			UpdateCache(message.SenderProtocol, message.SenderHardware, nowMilliseconds);
			FlushPending(message.SenderProtocol, message.SenderHardware, nowMilliseconds);
		}
		if (message.Operation == Arp.Request)
			SendArp(Arp.Reply, message.SenderHardware, message.SenderHardware, message.SenderProtocol);
		return true;
	}

	private void ReceiveIPv4(int length, ulong nowMilliseconds)
	{
		var result = IPv4.Parse(receiveBuffer, Ethernet.HeaderSize, length, out var header);
		if (result != IPv4ParseResult.Success)
		{
			if (result == IPv4ParseResult.BadChecksum)
				Statistics.BadChecksumDrops++;
			else if (result == IPv4ParseResult.Fragment)
				Statistics.FragmentDrops++;
			else if (result == IPv4ParseResult.Expired)
				Statistics.ExpiredDrops++;
			else
				Statistics.MalformedDrops++;
			return;
		}
		Statistics.IPv4PacketsReceived++;
		Statistics.IPv4BytesReceived += (uint)header.TotalLength;
		if (header.Protocol == Udp.Protocol && (header.Destination == 0xFFFFFFFF || (address != 0 && header.Destination == address)))
		{
			ReceiveUdp(header, nowMilliseconds);
			return;
		}
		if (address == 0 || header.Destination != address || header.Protocol != Icmp.Protocol)
			return;
		var icmpOffset = Ethernet.HeaderSize + header.HeaderLength;
		var icmpLength = header.TotalLength - header.HeaderLength;
		if (icmpLength >= Icmp.EchoHeaderSize && receiveBuffer[icmpOffset] != Icmp.EchoRequest && receiveBuffer[icmpOffset] != Icmp.EchoReply)
			return;
		var icmpResult = Icmp.ParseEcho(receiveBuffer, icmpOffset, icmpLength, out var echo);
		if (icmpResult != IcmpParseResult.Success)
		{
			if (icmpResult == IcmpParseResult.BadChecksum)
				Statistics.BadChecksumDrops++;
			else
				Statistics.MalformedDrops++;
			return;
		}
		Statistics.IcmpPacketsReceived++;
		Statistics.IcmpBytesReceived += (uint)icmpLength;
		if (echo.Type == Icmp.EchoReply)
		{
			if (PingStatus == PingState.Pending && header.Source == pingDestination && echo.Identifier == pingIdentifier && echo.Sequence == pingSequence
				&& unchecked(nowMilliseconds - pingStarted) < pingTimeout)
			{
				PingRoundTripMilliseconds = unchecked(nowMilliseconds - pingStarted);
				PingStatus = PingState.Succeeded;
			}
			return;
		}
		var packet = Pool.Rent();
		if (packet == null)
		{
			Statistics.PoolExhaustedDrops++;
			return;
		}
		var payloadLength = icmpLength - Icmp.EchoHeaderSize;
		if (!packet.TryAppend(payloadLength))
		{
			Pool.Return(packet);
			Statistics.MalformedDrops++;
			return;
		}
		for (var i = 0; i < payloadLength; i++)
			packet.Buffer[packet.Offset + i] = receiveBuffer[icmpOffset + Icmp.EchoHeaderSize + i];
		if (!Icmp.TryPrependEcho(packet, Icmp.EchoReply, echo.Identifier, echo.Sequence)
			|| !IPv4.TryPrepend(packet, address, header.Source, Icmp.Protocol, 64, nextIdentification++))
		{
			Pool.Return(packet);
			Statistics.MalformedDrops++;
			return;
		}
		if (SendIPv4(packet, header.Source, nowMilliseconds))
			Statistics.IcmpPacketsQueued++;
	}

	/// <summary>Starts one ICMP echo request on the stack owner.</summary>
	public bool BeginPing(NetworkAddress destination, ushort identifier, ushort sequence, ulong nowMilliseconds, ulong timeoutMilliseconds)
		=> destination.TryGetIPv4(out var ip) && BeginPing(ip, identifier, sequence, nowMilliseconds, timeoutMilliseconds);

	/// <summary>Starts one IPv4 ICMP echo request on the stack owner.</summary>
	public bool BeginPing(uint destination, ushort identifier, ushort sequence, ulong nowMilliseconds, ulong timeoutMilliseconds)
	{
		if (PingStatus == PingState.Pending || address == 0 || destination == 0 || destination == 0xFFFFFFFF || timeoutMilliseconds == 0)
			return false;
		var packet = Pool.Rent();
		if (packet == null)
		{
			Statistics.PoolExhaustedDrops++;
			PingStatus = PingState.Failed;
			return false;
		}
		if (!Icmp.TryPrependEcho(packet, Icmp.EchoRequest, identifier, sequence)
			|| !IPv4.TryPrepend(packet, address, destination, Icmp.Protocol, 64, nextIdentification++))
		{
			Pool.Return(packet);
			PingStatus = PingState.Failed;
			return false;
		}
		if (!SendIPv4(packet, destination, nowMilliseconds))
		{
			PingStatus = PingState.Failed;
			return false;
		}
		pendingPingPacket = null;
		for (var i = 0; i < pending.Length; i++)
			if (pending[i].Packet == packet)
				pendingPingPacket = packet;
		pingDestination = destination;
		pingIdentifier = identifier;
		pingSequence = sequence;
		pingStarted = nowMilliseconds;
		pingTimeout = timeoutMilliseconds;
		PingRoundTripMilliseconds = 0;
		PingStatus = PingState.Pending;
		Statistics.IcmpPacketsQueued++;
		return true;
	}

	/// <summary>Bind a UDP port for use exclusively by the stack owner.</summary>
	public UdpPort BindUdp(ushort port, int receiveCapacity)
	{
		if (port == 0 || receiveCapacity <= 0 || receiveCapacity > MaximumUdpReceiveCapacity)
			return default;
		UdpPortSlot free = null;
		for (var i = 0; i < udpPorts.Length; i++)
		{
			var slot = udpPorts[i];
			if (slot.Bound && slot.Port == port)
				return default;
			if (slot.CanBind && free == null)
				free = slot;
		}
		return free == null ? default : free.Bind(port, receiveCapacity);
	}

	public bool UnbindUdp(UdpPort port)
	{
		var slot = port.Slot;
		for (var i = 0; i < udpPorts.Length; i++)
		{
			if (slot == null || udpPorts[i] != slot)
				continue;
			slot.Clear();
			return true;
		}
		return false;
	}

	private void ReceiveUdp(IPv4Header ip, ulong nowMilliseconds)
	{
		var offset = Ethernet.HeaderSize + ip.HeaderLength;
		var length = ip.TotalLength - ip.HeaderLength;
		var result = Udp.Parse(receiveBuffer, offset, length, ip.Source, ip.Destination, out var udp);
		if (result != UdpParseResult.Success)
		{
			if (result == UdpParseResult.BadChecksum)
				Statistics.BadChecksumDrops++;
			else
				Statistics.MalformedDrops++;
			return;
		}
		Statistics.UdpPacketsReceived++;
		Statistics.UdpBytesReceived += udp.Length;
		for (var i = 0; i < udpPorts.Length; i++)
		{
			var port = udpPorts[i];
			if (!port.Bound || port.Port != udp.DestinationPort)
				continue;
			if (port.Full)
			{
				Statistics.UdpQueueDrops++;
				return;
			}
			var packet = Pool.Rent();
			if (packet == null)
			{
				Statistics.PoolExhaustedDrops++;
				return;
			}
			var payloadLength = udp.Length - Udp.HeaderSize;
			if (!packet.TryAppend(payloadLength))
			{
				Pool.Return(packet);
				Statistics.MalformedDrops++;
				return;
			}
			for (var j = 0; j < payloadLength; j++)
				packet.Buffer[packet.Offset + j] = receiveBuffer[offset + Udp.HeaderSize + j];
			port.Enqueue(packet, ip.Source, udp.SourcePort, nowMilliseconds);
			return;
		}
		Statistics.UdpNoPortDrops++;
	}

	/// <summary>Queues a datagram using an address-family-neutral destination.</summary>
	public bool SendUdp(UdpPort port, byte[] data, int offset, int length, NetworkAddress destination, ushort destinationPort, ulong nowMilliseconds)
		=> destination.TryGetIPv4(out var ip) && SendUdp(port, data, offset, length, ip, destinationPort, nowMilliseconds);

	/// <summary>Queues a datagram from a bound port; this method runs on the stack owner.</summary>
	public bool SendUdp(UdpPort port, byte[] data, int offset, int length, uint destination, ushort destinationPort, ulong nowMilliseconds)
		=> SendUdpForClient(port, data, offset, length, destination, destinationPort, nowMilliseconds, null);

	internal bool SendUdpForClient(UdpPort port, byte[] data, int offset, int length, uint destination, ushort destinationPort, ulong nowMilliseconds, IPendingNetworkPacketOwner owner)
	{
		var slot = port.Slot;
		var found = false;
		for (var i = 0; i < udpPorts.Length; i++)
			found |= slot != null && udpPorts[i] == slot;
		if (!found || destinationPort == 0 || data == null || offset < 0 || length < 0 || offset > data.Length - length || length > IPv4.MaximumPacketSize - IPv4.MinimumHeaderSize - Udp.HeaderSize)
			return false;
		var packet = Pool.Rent();
		if (packet == null)
		{
			Statistics.PoolExhaustedDrops++;
			return false;
		}
		packet.TryAppend(length);
		for (var i = 0; i < length; i++)
			packet.Buffer[packet.Offset + i] = data[offset + i];
		if (!Udp.TryPrepend(packet, port.Port, destinationPort, address, destination)
			|| !IPv4.TryPrepend(packet, address, destination, Udp.Protocol, 64, nextIdentification++))
		{
			Pool.Return(packet);
			Statistics.MalformedDrops++;
			return false;
		}
		if (!SendIPv4(packet, destination, nowMilliseconds, owner))
			return false;
		Statistics.UdpPacketsQueued++;
		Statistics.UdpBytesQueued += (uint)(length + Udp.HeaderSize);
		return true;
	}

	/// <summary>Consumes a packet containing a complete IPv4 datagram, even on failure.</summary>
	public bool SendIPv4(Packet packet, uint destination, ulong nowMilliseconds)
		=> SendIPv4(packet, destination, nowMilliseconds, null);

	private bool SendIPv4(Packet packet, uint destination, ulong nowMilliseconds, IPendingNetworkPacketOwner owner)
	{
		if (packet == null || packet.Owner != Pool || !packet.InUse)
			return false;
		if (destination == 0xFFFFFFFF)
			return SendFrame(packet, MacAddress.Broadcast, Ethernet.IPv4Type);
		var nextHop = IPv4.NextHop(destination, address, mask, gateway);
		if (address == 0 || nextHop == 0)
		{
			Statistics.NoRouteDrops++;
			Pool.Return(packet);
			return false;
		}
		if (TryLookup(nextHop, nowMilliseconds, out var hardware))
			return SendFrame(packet, hardware, Ethernet.IPv4Type);
		for (var i = 0; i < pending.Length; i++)
		{
			if (pending[i].Packet != null)
				continue;
			pending[i].Packet = packet;
			pending[i].Owner = owner;
			pending[i].NextHop = nextHop;
			pending[i].Started = nowMilliseconds;
			pending[i].LastRequest = nowMilliseconds;
			SendArp(Arp.Request, MacAddress.Broadcast, default, nextHop);
			return true;
		}
		Statistics.PendingDrops++;
		Pool.Return(packet);
		return false;
	}

	public void Tick(ulong nowMilliseconds)
	{
		if (PingStatus == PingState.Pending && unchecked(nowMilliseconds - pingStarted) >= pingTimeout)
		{
			PingStatus = PingState.TimedOut;
			if (pendingPingPacket != null)
			{
				for (var i = 0; i < pending.Length; i++)
				{
					if (pending[i].Packet != pendingPingPacket)
						continue;
					Pool.Return(pending[i].Packet);
					pending[i].Packet = null;
					pending[i].Owner = null;
					Statistics.PendingDrops++;
					break;
				}
				pendingPingPacket = null;
			}
		}
		for (var i = 0; i < pending.Length; i++)
		{
			if (pending[i].Packet == null)
				continue;
			if (unchecked(nowMilliseconds - pending[i].Started) >= ArpTimeout)
			{
				if (pending[i].Packet == pendingPingPacket)
					pendingPingPacket = null;
				Pool.Return(pending[i].Packet);
				pending[i].Packet = null;
				pending[i].Owner = null;
				Statistics.PendingDrops++;
			}
			else if (unchecked(nowMilliseconds - pending[i].LastRequest) >= ArpRetryInterval)
			{
				pending[i].LastRequest = nowMilliseconds;
				SendArp(Arp.Request, MacAddress.Broadcast, default, pending[i].NextHop);
			}
		}
		Timers.Tick(nowMilliseconds);
	}

	internal void CancelPending(IPendingNetworkPacketOwner owner)
	{
		for (var i = 0; i < pending.Length; i++)
		{
			if (pending[i].Packet == null || pending[i].Owner != owner)
				continue;
			Pool.Return(pending[i].Packet);
			pending[i].Packet = null;
			pending[i].Owner = null;
			Statistics.PendingDrops++;
		}
	}

	private bool TryLookup(uint ip, ulong now, out MacAddress hardware)
	{
		for (var i = 0; i < cache.Length; i++)
		{
			if (cache[i].Used && unchecked(now - cache[i].Updated) >= ArpLifetime)
				cache[i].Used = false;
			if (cache[i].Used && cache[i].Address == ip)
			{
				hardware = cache[i].Hardware;
				return true;
			}
		}
		hardware = default;
		return false;
	}

	private void UpdateCache(uint ip, MacAddress hardware, ulong now)
	{
		var index = -1;
		for (var i = 0; i < cache.Length; i++)
		{
			if (cache[i].Used && cache[i].Address == ip)
			{
				index = i;
				break;
			}
			if (index < 0 || (cache[index].Used && (!cache[i].Used || unchecked(now - cache[i].Updated) > unchecked(now - cache[index].Updated))))
				index = i;
		}
		cache[index].Used = true;
		cache[index].Address = ip;
		cache[index].Hardware = hardware;
		cache[index].Updated = now;
	}

	private void FlushPending(uint ip, MacAddress hardware, ulong nowMilliseconds)
	{
		for (var i = 0; i < pending.Length; i++)
		{
			if (pending[i].Packet == null || pending[i].NextHop != ip)
				continue;
			var packet = pending[i].Packet;
			var pingExpired = packet == pendingPingPacket && PingStatus == PingState.Pending
				&& unchecked(nowMilliseconds - pingStarted) >= pingTimeout;
			var expired = unchecked(nowMilliseconds - pending[i].Started) >= ArpTimeout || pingExpired
				|| (pending[i].Owner != null && !pending[i].Owner.IsPendingPacketValid(nowMilliseconds));
			if (packet == pendingPingPacket)
				pendingPingPacket = null;
			pending[i].Packet = null;
			pending[i].Owner = null;
			if (expired)
			{
				Pool.Return(packet);
				Statistics.PendingDrops++;
				if (pingExpired)
					PingStatus = PingState.TimedOut;
			}
			else
				SendFrame(packet, hardware, Ethernet.IPv4Type);
		}
	}

	private bool SendArp(ushort operation, MacAddress destination, MacAddress targetHardware, uint targetAddress)
	{
		var packet = Pool.Rent();
		if (packet == null)
		{
			Statistics.PoolExhaustedDrops++;
			return false;
		}
		var message = new ArpMessage(operation, localMac, address, targetHardware, targetAddress);
		if (!Arp.TryAppend(packet, message))
		{
			Pool.Return(packet);
			Statistics.MalformedDrops++;
			return false;
		}
		if (!SendFrame(packet, destination, Ethernet.ArpType))
			return false;
		Statistics.ArpPacketsSent++;
		Statistics.ArpBytesSent += Arp.MessageSize;
		return true;
	}

	private bool SendFrame(Packet packet, MacAddress destination, ushort etherType)
	{
		if (!Ethernet.TryPrepend(packet, new EthernetHeader(destination, localMac, etherType)))
		{
			Pool.Return(packet);
			Statistics.MalformedDrops++;
			return false;
		}
		var success = device.SendPacket(packet.Buffer, (uint)packet.Offset, (uint)packet.Length);
		if (success)
		{
			Statistics.EthernetPacketsSent++;
			Statistics.EthernetBytesSent += (uint)packet.Length;
			if (etherType == Ethernet.IPv4Type && IPv4.Parse(packet.Buffer, packet.Offset + Ethernet.HeaderSize, packet.Length - Ethernet.HeaderSize, out var ip) == IPv4ParseResult.Success)
			{
				Statistics.IPv4PacketsSent++;
				Statistics.IPv4BytesSent += (uint)ip.TotalLength;
				if (ip.Protocol == Icmp.Protocol)
				{
					Statistics.IcmpPacketsSent++;
					Statistics.IcmpBytesSent += (uint)(ip.TotalLength - ip.HeaderLength);
				}
				else if (ip.Protocol == Udp.Protocol)
				{
					Statistics.UdpPacketsSent++;
					Statistics.UdpBytesSent += (uint)(ip.TotalLength - ip.HeaderLength);
				}
			}
		}
		else
			Statistics.DeviceTransmitDrops++;
		Pool.Return(packet);
		return success;
	}
}

public sealed class NetworkStatistics
{
	public ulong EthernetPacketsReceived { get; internal set; }
	public ulong EthernetBytesReceived { get; internal set; }
	public ulong EthernetPacketsSent { get; internal set; }
	public ulong EthernetBytesSent { get; internal set; }
	public ulong ArpPacketsReceived { get; internal set; }
	public ulong ArpBytesReceived { get; internal set; }
	public ulong ArpPacketsSent { get; internal set; }
	public ulong ArpBytesSent { get; internal set; }
	public ulong IPv4PacketsReceived { get; internal set; }
	public ulong IPv4BytesReceived { get; internal set; }
	public ulong IPv4PacketsSent { get; internal set; }
	public ulong IPv4BytesSent { get; internal set; }
	public ulong IcmpPacketsReceived { get; internal set; }
	public ulong IcmpBytesReceived { get; internal set; }
	public ulong IcmpPacketsQueued { get; internal set; }
	public ulong IcmpPacketsSent { get; internal set; }
	public ulong IcmpBytesSent { get; internal set; }
	public ulong UdpPacketsReceived { get; internal set; }
	public ulong UdpBytesReceived { get; internal set; }
	public ulong UdpPacketsQueued { get; internal set; }
	public ulong UdpBytesQueued { get; internal set; }
	public ulong UdpPacketsSent { get; internal set; }
	public ulong UdpBytesSent { get; internal set; }
	public ulong UdpQueueDrops { get; internal set; }
	public ulong UdpNoPortDrops { get; internal set; }
	public ulong EthernetDestinationDrops { get; internal set; }
	public ulong LastFilteredDestination { get; internal set; }
	public ulong UnsupportedEtherTypeDrops { get; internal set; }
	public ulong MalformedDrops { get; internal set; }
	public ulong BadChecksumDrops { get; internal set; }
	public ulong FragmentDrops { get; internal set; }
	public ulong ExpiredDrops { get; internal set; }
	public ulong NoRouteDrops { get; internal set; }
	public ulong PoolExhaustedDrops { get; internal set; }
	public ulong PendingDrops { get; internal set; }
	public ulong DeviceTransmitDrops { get; internal set; }
}
