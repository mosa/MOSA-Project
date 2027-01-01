// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Network.API;

namespace Mosa.Network;

public enum DhcpState
{
	Stopped,
	Selecting,
	Requesting,
	Bound,
	Renewing,
	Fallback
}

/// <summary>Single-owner DHCPv4 client driven by stack polling and timers.</summary>
public sealed class DhcpClient : INetworkTimerTarget, IUdpReceiver
{
	private const int BootpSize = 240;
	private const ulong RetryInterval = 4000;
	private const ulong AcquisitionTimeout = 20000;
	private readonly NetworkStack stack;
	private readonly UdpPort port;
	private readonly byte[] buffer = new byte[1472];
	private readonly MacAddress mac;
	private readonly uint fallbackAddress;
	private readonly uint fallbackMask;
	private readonly uint fallbackGateway;
	private readonly uint fallbackDns;
	private uint transaction;
	private uint offeredAddress;
	private uint server;
	private ulong started;
	private ulong lastSent;
	private ulong leaseStarted;
	private ulong leaseMilliseconds;
	private ulong renewalMilliseconds;

	public DhcpState State { get; private set; }
	public uint Address { get; private set; }
	public uint Mask { get; private set; }
	public uint Gateway { get; private set; }
	public uint Dns { get; private set; }
	public ulong InvalidReplies { get; private set; }
	public ulong SendFailures { get; private set; }
	public ulong TimerFailures { get; private set; }
	public NetworkConfiguration Configuration
	{
		get
		{
			if (Address == 0 || (State != DhcpState.Bound && State != DhcpState.Renewing && State != DhcpState.Fallback))
				return default;
			return new NetworkConfiguration(NetworkAddress.FromIPv4NetworkOrder(Address), NetworkAddress.FromIPv4NetworkOrder(Mask),
				Gateway == 0 ? default : NetworkAddress.FromIPv4NetworkOrder(Gateway), Dns == 0 ? default : NetworkAddress.FromIPv4NetworkOrder(Dns),
				State == DhcpState.Fallback ? NetworkConfigurationSource.Static : NetworkConfigurationSource.Dhcp);
		}
	}

	public DhcpClient(NetworkStack stack, uint fallbackAddress = 0, uint fallbackMask = 0, uint fallbackGateway = 0, uint fallbackDns = 0)
	{
		if (stack == null)
			throw new ArgumentNullException(nameof(stack));
		this.stack = stack;
		mac = stack.LocalMac;
		this.fallbackAddress = fallbackAddress;
		this.fallbackMask = fallbackMask;
		this.fallbackGateway = fallbackGateway;
		this.fallbackDns = fallbackDns;
		port = stack.BindUdp(68, 4);
		if (!port.IsBound)
			throw new InvalidOperationException("DHCP client port is unavailable");
		port.Slot.SetReceiver(this);
	}

	public void Start(uint transactionId, ulong nowMilliseconds, bool enabled = true)
	{
		stack.Timers.Cancel(this);
		transaction = transactionId;
		offeredAddress = 0;
		server = 0;
		Address = Mask = Gateway = Dns = 0;
		stack.Configure(0, 0, 0);
		if (!enabled)
		{
			UseFallback();
			return;
		}
		State = DhcpState.Selecting;
		started = nowMilliseconds;
		lastSent = nowMilliseconds;
		if (ScheduleTimer(nowMilliseconds, RetryInterval))
			Send(nowMilliseconds);
	}

	void IUdpReceiver.OnUdpReceived(ulong nowMilliseconds) => Tick(nowMilliseconds);

	void INetworkTimerTarget.OnNetworkTimer(ulong nowMilliseconds) => Tick(nowMilliseconds);

	public void Tick(ulong nowMilliseconds)
	{
		if (((State == DhcpState.Bound || State == DhcpState.Renewing) && unchecked(nowMilliseconds - leaseStarted) >= leaseMilliseconds)
			|| ((State == DhcpState.Selecting || State == DhcpState.Requesting) && unchecked(nowMilliseconds - started) >= AcquisitionTimeout))
			UseFallback();
		while (port.TryReceive(buffer, 0, buffer.Length, out var length, out _, out var sourcePort))
		{
			if (sourcePort != 67 || !HandleReply(length, nowMilliseconds))
				InvalidReplies++;
		}
		if (State == DhcpState.Bound && unchecked(nowMilliseconds - leaseStarted) >= renewalMilliseconds)
		{
			State = DhcpState.Renewing;
			lastSent = nowMilliseconds;
			Send(nowMilliseconds);
		}
		else if ((State == DhcpState.Selecting || State == DhcpState.Requesting || State == DhcpState.Renewing)
			&& unchecked(nowMilliseconds - lastSent) >= RetryInterval)
		{
			lastSent = nowMilliseconds;
			Send(nowMilliseconds);
		}
		if (State == DhcpState.Selecting || State == DhcpState.Requesting)
		{
			var retry = RetryInterval - unchecked(nowMilliseconds - lastSent);
			var remaining = AcquisitionTimeout - unchecked(nowMilliseconds - started);
			ScheduleTimer(nowMilliseconds, retry < remaining ? retry : remaining);
		}
		else if (State == DhcpState.Bound)
			ScheduleTimer(nowMilliseconds, renewalMilliseconds - unchecked(nowMilliseconds - leaseStarted));
		else if (State == DhcpState.Renewing)
		{
			var retry = RetryInterval - unchecked(nowMilliseconds - lastSent);
			var remaining = leaseMilliseconds - unchecked(nowMilliseconds - leaseStarted);
			ScheduleTimer(nowMilliseconds, retry < remaining ? retry : remaining);
		}
		else
			stack.Timers.Cancel(this);
	}

	private bool ScheduleTimer(ulong nowMilliseconds, ulong delay)
	{
		if (stack.Timers.Schedule(this, nowMilliseconds, delay))
			return true;
		TimerFailures++;
		UseFallback();
		return false;
	}

	private bool HandleReply(int length, ulong now)
	{
		if (length < BootpSize || buffer[0] != 2 || buffer[1] != 1 || buffer[2] != 6 || NetworkByteOrder.Read32(buffer, 4) != transaction
			|| NetworkByteOrder.Read32(buffer, 236) != 0x63825363)
			return false;
		if (!MacAddress.TryRead(buffer, 28, out var replyMac) || !replyMac.Matches(mac))
			return false;
		byte type = 0;
		uint replyServer = 0, mask = 0, gateway = 0, dns = 0, lease = 0, t1 = 0;
		var haveType = false;
		var haveServer = false;
		var end = false;
		var position = BootpSize;
		while (position < length)
		{
			var code = buffer[position++];
			if (code == 0)
				continue;
			if (code == 255)
			{
				end = true;
				break;
			}
			if (position >= length)
				return false;
			var size = buffer[position++];
			if (size > length - position)
				return false;
			if (code == 53)
			{
				if (haveType || size != 1)
					return false;
				haveType = true;
				type = buffer[position];
			}
			else if (code == 54)
			{
				if (haveServer || size != 4)
					return false;
				haveServer = true;
				replyServer = NetworkByteOrder.Read32(buffer, position);
			}
			else if (code == 1 || code == 51 || code == 58)
			{
				if (size != 4)
					return false;
				var value = NetworkByteOrder.Read32(buffer, position);
				if (code == 1) mask = value;
				else if (code == 51) lease = value;
				else t1 = value;
			}
			else if (code == 3 || code == 6)
			{
				if (size < 4 || (size & 3) != 0)
					return false;
				if (code == 3) gateway = NetworkByteOrder.Read32(buffer, position);
				else dns = NetworkByteOrder.Read32(buffer, position);
			}
			position += size;
		}
		if (!end || !haveType || !haveServer || replyServer == 0)
			return false;
		var offered = NetworkByteOrder.Read32(buffer, 16);
		if (State == DhcpState.Selecting && type == 2 && offered != 0)
		{
			offeredAddress = offered;
			server = replyServer;
			State = DhcpState.Requesting;
			lastSent = now;
			Send(now);
			return true;
		}
		if ((State != DhcpState.Requesting && State != DhcpState.Renewing) || replyServer != server)
			return false;
		if (type == 6)
		{
			UseFallback();
			return true;
		}
		if (type != 5 || lease == 0 || (State == DhcpState.Requesting && offered != offeredAddress)
			|| (State == DhcpState.Renewing && offered != 0 && offered != Address))
			return false;
		if (State == DhcpState.Renewing)
		{
			if (offered == 0) offered = Address;
			if (mask == 0) mask = Mask;
			if (gateway == 0) gateway = Gateway;
			if (dns == 0) dns = Dns;
		}
		if (mask == 0 || offered == 0)
			return false;
		if (t1 == 0 || t1 >= lease)
			t1 = lease / 2;
		if (t1 == 0)
			return false;
		leaseMilliseconds = (ulong)lease * 1000;
		renewalMilliseconds = (ulong)t1 * 1000;
		leaseStarted = now;
		var changed = offered != Address || mask != Mask || gateway != Gateway;
		Address = offered;
		Mask = mask;
		Gateway = gateway;
		Dns = dns;
		State = DhcpState.Bound;
		if (changed)
			stack.Configure(Address, Mask, Gateway);
		return true;
	}

	private void UseFallback()
	{
		Address = fallbackAddress;
		Mask = fallbackMask;
		Gateway = fallbackGateway;
		Dns = fallbackDns;
		State = DhcpState.Fallback;
		stack.Configure(Address, Mask, Gateway);
	}

	private void Send(ulong now)
	{
		for (var i = 0; i < buffer.Length; i++)
			buffer[i] = 0;
		buffer[0] = 1;
		buffer[1] = 1;
		buffer[2] = 6;
		NetworkByteOrder.Write32(buffer, 4, transaction);
		NetworkByteOrder.Write16(buffer, 10, 0x8000);
		if (State == DhcpState.Renewing)
			NetworkByteOrder.Write32(buffer, 12, Address);
		mac.Write(buffer, 28);
		NetworkByteOrder.Write32(buffer, 236, 0x63825363);
		var position = BootpSize;
		buffer[position++] = 53;
		buffer[position++] = 1;
		buffer[position++] = State == DhcpState.Selecting ? (byte)1 : (byte)3;
		if (State == DhcpState.Requesting)
		{
			buffer[position++] = 50;
			buffer[position++] = 4;
			NetworkByteOrder.Write32(buffer, position, offeredAddress);
			position += 4;
			buffer[position++] = 54;
			buffer[position++] = 4;
			NetworkByteOrder.Write32(buffer, position, server);
			position += 4;
		}
		buffer[position++] = 55;
		buffer[position++] = 4;
		buffer[position++] = 1;
		buffer[position++] = 3;
		buffer[position++] = 6;
		buffer[position++] = 58;
		buffer[position++] = 255;
		if (!stack.SendUdp(port, buffer, 0, position, 0xFFFFFFFF, 67, now))
			SendFailures++;
	}
}
