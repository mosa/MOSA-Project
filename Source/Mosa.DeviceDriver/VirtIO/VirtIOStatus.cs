// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Device status bits shared by VirtIO transports.
/// </summary>
public static class VirtIOStatus
{
	public const uint Reset = 0;
	public const uint Acknowledge = 1;
	public const uint Driver = 2;
	public const uint DriverOk = 4;
	public const uint FeaturesOk = 8;
	public const uint DeviceNeedsReset = 64;
	public const uint Failed = 128;
}
