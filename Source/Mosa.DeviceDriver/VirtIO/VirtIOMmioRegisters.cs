// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Register offsets for the modern VirtIO-MMIO version 2 transport.
/// </summary>
public static class VirtIOMmioRegisters
{
	public const uint MagicValue = 0x000;
	public const uint Version = 0x004;
	public const uint DeviceID = 0x008;
	public const uint VendorID = 0x00C;
	public const uint DeviceFeatures = 0x010;
	public const uint DeviceFeaturesSelect = 0x014;
	public const uint DriverFeatures = 0x020;
	public const uint DriverFeaturesSelect = 0x024;
	public const uint QueueSelect = 0x030;
	public const uint QueueSizeMax = 0x034;
	public const uint QueueSize = 0x038;
	public const uint QueueReady = 0x044;
	public const uint QueueNotify = 0x050;
	public const uint InterruptStatus = 0x060;
	public const uint InterruptACK = 0x064;
	public const uint Status = 0x070;
	public const uint QueueDescriptorLow = 0x080;
	public const uint QueueDescriptorHigh = 0x084;
	public const uint QueueDriverLow = 0x090;
	public const uint QueueDriverHigh = 0x094;
	public const uint QueueDeviceLow = 0x0A0;
	public const uint QueueDeviceHigh = 0x0A4;
	public const uint ConfigGeneration = 0x0FC;
	public const uint Config = 0x100;

	public const uint Magic = 0x74726976;
	public const uint ModernVersion = 2;
}
