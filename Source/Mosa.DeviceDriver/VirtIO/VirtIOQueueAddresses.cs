// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Device-visible addresses of the three split virtqueue areas.
/// </summary>
public readonly struct VirtIOQueueAddresses
{
	public ulong Descriptor { get; }

	public ulong Available { get; }

	public ulong Used { get; }

	public VirtIOQueueAddresses(ulong descriptor, ulong available, ulong used)
	{
		Descriptor = descriptor;
		Available = available;
		Used = used;
	}
}
