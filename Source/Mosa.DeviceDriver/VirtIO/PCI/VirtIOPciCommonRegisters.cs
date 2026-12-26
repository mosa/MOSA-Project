// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Offsets in the modern VirtIO PCI common configuration structure.
/// </summary>
public static class VirtIOPciCommonRegisters
{
	public const uint DeviceFeatureSelect = 0;
	public const uint DeviceFeature = 4;
	public const uint DriverFeatureSelect = 8;
	public const uint DriverFeature = 12;
	public const uint ConfigMsixVector = 16;
	public const uint NumQueues = 18;
	public const uint DeviceStatus = 20;
	public const uint ConfigGeneration = 21;
	public const uint QueueSelect = 22;
	public const uint QueueSize = 24;
	public const uint QueueMsixVector = 26;
	public const uint QueueEnable = 28;
	public const uint QueueNotifyOffset = 30;
	public const uint QueueDescriptorLow = 32;
	public const uint QueueDescriptorHigh = 36;
	public const uint QueueDriverLow = 40;
	public const uint QueueDriverHigh = 44;
	public const uint QueueDeviceLow = 48;
	public const uint QueueDeviceHigh = 52;
	public const uint QueueNotificationData = 56;
	public const uint QueueReset = 58;
	public const uint BaselineSize = 56;
}
