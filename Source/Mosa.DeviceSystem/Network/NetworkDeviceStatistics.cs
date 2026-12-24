// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Network;

/// <summary>A consistent snapshot of software-observed network device activity.</summary>
public readonly struct NetworkDeviceStatistics
{
	public ulong TransmitPackets { get; }
	public ulong TransmitBytes { get; }
	public ulong TransmitRejected { get; }
	public ulong ReceivePackets { get; }
	public ulong ReceiveBytes { get; }
	public ulong ReceiveErrors { get; }

	internal NetworkDeviceStatistics(ulong transmitPackets, ulong transmitBytes, ulong transmitRejected,
		ulong receivePackets, ulong receiveBytes, ulong receiveErrors)
	{
		TransmitPackets = transmitPackets;
		TransmitBytes = transmitBytes;
		TransmitRejected = transmitRejected;
		ReceivePackets = receivePackets;
		ReceiveBytes = receiveBytes;
		ReceiveErrors = receiveErrors;
	}
}

/// <summary>Collects device-level counts and provides synchronized snapshots.</summary>
public sealed class NetworkDeviceCounters
{
	private readonly object sync = new object();
	private ulong transmitPackets;
	private ulong transmitBytes;
	private ulong transmitRejected;
	private ulong receivePackets;
	private ulong receiveBytes;
	private ulong receiveErrors;

	public void RecordTransmit(uint bytes)
	{
		lock (sync)
		{
			transmitPackets++;
			transmitBytes += bytes;
		}
	}

	public void RecordTransmitRejected()
	{
		lock (sync)
			transmitRejected++;
	}

	public void RecordReceive(uint bytes)
	{
		lock (sync)
		{
			receivePackets++;
			receiveBytes += bytes;
		}
	}

	public void RecordReceiveError()
	{
		lock (sync)
			receiveErrors++;
	}

	public NetworkDeviceStatistics GetSnapshot()
	{
		lock (sync)
			return new NetworkDeviceStatistics(transmitPackets, transmitBytes, transmitRejected, receivePackets, receiveBytes, receiveErrors);
	}
}
