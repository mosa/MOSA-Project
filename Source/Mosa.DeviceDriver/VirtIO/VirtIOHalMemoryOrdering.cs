// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Adapts explicit HAL barriers and DMA synchronization to VirtIO ordering.
/// Unsupported platform operations continue to throw NotSupportedException.
/// </summary>
public sealed class VirtIOHalMemoryOrdering : IVirtIOMemoryOrdering
{
	private readonly BaseHardwareAbstraction hal;

	public VirtIOHalMemoryOrdering(BaseHardwareAbstraction hal)
	{
		this.hal = hal ?? throw new ArgumentNullException(nameof(hal));
	}

	public void Release() => hal.MemoryBarrier();

	public void Acquire() => hal.MemoryBarrier();

	public void Synchronize(IVirtIOMemory memory, VirtIODmaDirection direction)
	{
		if (memory == null)
			throw new ArgumentNullException(nameof(memory));
		if (!(memory is VirtIODmaMemory dmaMemory))
			throw new ArgumentException("HAL DMA synchronization requires a VirtIODmaMemory instance", nameof(memory));
		dmaMemory.Synchronize(this, hal, Convert(direction));
	}

	private static DmaDirection Convert(VirtIODmaDirection direction)
	{
		switch (direction)
		{
			case VirtIODmaDirection.ToDevice: return DmaDirection.ToDevice;
			case VirtIODmaDirection.FromDevice: return DmaDirection.FromDevice;
			case VirtIODmaDirection.Bidirectional: return DmaDirection.Bidirectional;
			default: throw new ArgumentOutOfRangeException(nameof(direction));
		}
	}
}
