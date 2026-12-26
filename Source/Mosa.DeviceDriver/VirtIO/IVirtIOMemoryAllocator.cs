// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Allocates physically contiguous memory shared with a VirtIO device.
/// </summary>
public interface IVirtIOMemoryAllocator
{
	IVirtIOMemory Allocate(uint size, uint alignment);
}
