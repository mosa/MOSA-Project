// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Network.API;

namespace Mosa.Network;

public enum DnsState
{
	Idle,
	Pending,
	Succeeded,
	TimedOut,
	Failed
}

/// <summary>Single-owner asynchronous DNS A-query engine driven by stack polling and timers.</summary>
public sealed class DnsResolver : INetworkTimerTarget, IUdpReceiver, IPendingNetworkPacketOwner
{
	private struct CacheEntry
	{
		public string Name;
		public uint Address;
		public uint Server;
		public ulong Added;
		public ulong Lifetime;
	}

	private readonly NetworkStack stack;
	private readonly UdpPort port;
	private readonly byte[] response = new byte[1472];
	private readonly CacheEntry[] cache;
	private string name;
	private ushort identifier;
	private uint server;
	private ulong started;
	private ulong timeout;

	public DnsState State { get; private set; }
	public uint Address { get; private set; }
	public NetworkAddress ResolvedAddress => State == DnsState.Succeeded ? NetworkAddress.FromIPv4NetworkOrder(Address) : default;
	public ulong InvalidResponses { get; private set; }
	public ulong TimerFailures { get; private set; }

	public DnsResolver(NetworkStack stack, ushort localPort, int cacheSize = 8)
	{
		if (stack == null)
			throw new ArgumentNullException(nameof(stack));
		if (cacheSize <= 0)
			throw new ArgumentOutOfRangeException(nameof(cacheSize));
		this.stack = stack;
		cache = new CacheEntry[cacheSize];
		port = stack.BindUdp(localPort, 4);
		if (!port.IsBound)
			throw new InvalidOperationException("DNS client port is unavailable");
		port.Slot.SetReceiver(this);
	}

	public bool Start(string host, NetworkAddress serverAddress, ushort queryId, ulong nowMilliseconds, ulong timeoutMilliseconds)
		=> serverAddress.TryGetIPv4(out var server) && Start(host, server, queryId, nowMilliseconds, timeoutMilliseconds);

	public bool Start(string host, uint serverAddress, ushort queryId, ulong nowMilliseconds, ulong timeoutMilliseconds)
	{
		if (State == DnsState.Pending || string.IsNullOrEmpty(host) || serverAddress == 0 || timeoutMilliseconds == 0)
			return false;
		for (var i = 0; i < cache.Length; i++)
		{
			if (cache[i].Name != null && unchecked(nowMilliseconds - cache[i].Added) >= cache[i].Lifetime)
				cache[i].Name = null;
			if (cache[i].Name == host && cache[i].Server == serverAddress)
			{
				Address = cache[i].Address;
				State = DnsState.Succeeded;
				return true;
			}
		}
		var packet = stack.Pool.Rent();
		if (packet == null)
		{
			State = DnsState.Failed;
			return false;
		}
		if (!DnsWire.TryAppendQuery(packet, queryId, host))
		{
			stack.Pool.Return(packet);
			State = DnsState.Failed;
			return false;
		}
		if (!stack.Timers.Schedule(this, nowMilliseconds, timeoutMilliseconds))
		{
			stack.Pool.Return(packet);
			TimerFailures++;
			State = DnsState.Failed;
			return false;
		}
		var sent = stack.SendUdpForClient(port, packet.Buffer, packet.Offset, packet.Length, serverAddress, 53, nowMilliseconds, this);
		stack.Pool.Return(packet);
		if (!sent)
		{
			stack.Timers.Cancel(this);
			State = DnsState.Failed;
			return false;
		}
		name = host;
		identifier = queryId;
		server = serverAddress;
		started = nowMilliseconds;
		timeout = timeoutMilliseconds;
		Address = 0;
		State = DnsState.Pending;
		return true;
	}

	void IUdpReceiver.OnUdpReceived(ulong nowMilliseconds) => Tick(nowMilliseconds);

	void INetworkTimerTarget.OnNetworkTimer(ulong nowMilliseconds) => Tick(nowMilliseconds);

	bool IPendingNetworkPacketOwner.IsPendingPacketValid(ulong nowMilliseconds)
		=> State == DnsState.Pending && unchecked(nowMilliseconds - started) < timeout;

	public void Tick(ulong nowMilliseconds)
	{
		if (State == DnsState.Pending && unchecked(nowMilliseconds - started) >= timeout)
			State = DnsState.TimedOut;
		while (port.TryReceive(response, 0, response.Length, out var length, out var source, out var sourcePort))
		{
			if (State != DnsState.Pending || source != server || sourcePort != 53)
			{
				InvalidResponses++;
				continue;
			}
			var result = DnsWire.ParseResponse(response, 0, length, identifier, name, out var address, out var ttl);
			if (result == DnsParseResult.Malformed)
			{
				InvalidResponses++;
				continue;
			}
			if (result != DnsParseResult.Success)
			{
				State = DnsState.Failed;
				continue;
			}
			Address = address;
			State = DnsState.Succeeded;
			if (ttl != 0)
			{
				var target = 0;
				for (var i = 0; i < cache.Length; i++)
				{
					if (cache[i].Name == null || unchecked(nowMilliseconds - cache[i].Added) >= cache[i].Lifetime)
					{
						target = i;
						break;
					}
					if (unchecked(nowMilliseconds - cache[i].Added) > unchecked(nowMilliseconds - cache[target].Added))
						target = i;
				}
				cache[target].Name = name;
				cache[target].Server = server;
				cache[target].Address = address;
				cache[target].Added = nowMilliseconds;
				cache[target].Lifetime = (ulong)ttl * 1000;
			}
		}
		if (State != DnsState.Pending)
		{
			stack.Timers.Cancel(this);
			stack.CancelPending(this);
		}
	}
}
