// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Platform services owned alongside a framework protocol. Disposal occurs only
/// after the protocol has reset the device and released its DMA buffers.
/// </summary>
internal interface IVirtIOFrameworkRuntime
{
	IVirtIOTransport Transport { get; }

	IVirtIOInitializationWait Wait { get; }

	IVirtIOMemoryAllocator Allocator { get; }

	IVirtIOMemoryOrdering Ordering { get; }

	IVirtIOMemory AllocateFrameBuffer(uint size, uint alignment);

	bool TryDispose(out string error);
}
