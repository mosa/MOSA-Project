// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Framework-adapter boundary for the transport-neutral VirtIO network protocol.
/// </summary>
internal interface IVirtIONetDeviceProtocol
{
	byte[] MACAddress { get; }

	void Initialize();

	bool SendPacket(byte[] packet, uint offset, uint length);

	int ReceivePacket(byte[] packet);

	bool TryDispose(out string error);
}
