// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Memory ordering and DMA synchronization required by a VirtIO transport.
/// </summary>
public interface IVirtIOMemoryOrdering
{
	void Release();

	void Acquire();

	void Synchronize(IVirtIOMemory memory, VirtIODmaDirection direction);
}

public enum VirtIODmaDirection
{
	ToDevice,
	FromDevice,
	Bidirectional
}
