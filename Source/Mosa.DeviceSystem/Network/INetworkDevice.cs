// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Network;

/// <summary>
/// Provides access to a network device and Ethernet frame transmission.
/// </summary>
public interface INetworkDevice
{
	byte[] MACAddress { get; }

	NetworkDeviceStatistics GetStatistics();

	bool SendPacket(byte[] packet);

	bool SendPacket(byte[] packet, uint offset, uint length);

	int ReceivePacket(byte[] packet);
}
