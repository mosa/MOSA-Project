// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Bus-specific operations required by the transport-neutral VirtIO core.
/// </summary>
public interface IVirtIOTransport
{
	uint DeviceID { get; }

	uint VendorID { get; }

	uint ReadStatus();

	void WriteStatus(uint value);

	uint ReadDeviceFeatures(uint selector);

	void WriteDriverFeatures(uint selector, uint value);

	bool TryGetQueue(ushort index, out uint maximumSize, out bool ready);

	void ConfigureQueue(ushort index, uint size, VirtIOQueueAddresses addresses);

	void SetQueueReady(ushort index, bool ready);

	void Notify(ushort index, uint notificationData);

	uint ReadConfigGeneration();

	byte ReadConfig8(uint offset);

	ushort ReadConfig16(uint offset);

	uint ReadConfig32(uint offset);

	ulong ReadConfig64(uint offset);

	void WriteConfig8(uint offset, byte value);

	void WriteConfig16(uint offset, ushort value);

	void WriteConfig32(uint offset, uint value);

	uint ReadInterruptStatus();

	void AcknowledgeInterrupt(uint handledMask);

	void Reset();

	bool TryDispose(out string error);
}
