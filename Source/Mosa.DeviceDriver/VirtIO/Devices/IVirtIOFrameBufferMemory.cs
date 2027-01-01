// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Misc;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Internal bounded CPU view of an owned DMA allocation. This is separate from
/// IVirtIOMemory so existing transport and test implementations remain compatible.
/// </summary>
internal interface IVirtIOFrameBufferMemory
{
	ConstrainedPointer Cpu { get; }
}
