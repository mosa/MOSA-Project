// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Framework.MMIO;

public delegate BaseDeviceDriver InstantiateMMIODeviceDriver(MMIODeviceConfiguration configuration);

/// <summary>
/// Matches a driver to an MMIO device using its subsystem identifiers.
/// </summary>
public class MMIODeviceDriverRegistryEntry : DeviceDriverRegistryEntry
{
	public override DeviceBusType BusType => DeviceBusType.MMIO;

	public uint DeviceID { get; set; }

	public uint VendorID { get; set; }

	public bool MatchVendorID { get; set; }

	public InstantiateMMIODeviceDriver ConfigurationFactory { get; set; }

	public BaseDeviceDriver CreateDevice(MMIODeviceConfiguration configuration) =>
		ConfigurationFactory == null ? Factory() : ConfigurationFactory(configuration);

	public bool IsMatch(MMIODeviceConfiguration configuration, uint deviceID, uint vendorID)
	{
		if (configuration == null || DeviceID != deviceID)
			return false;
		return !MatchVendorID || VendorID == vendorID;
	}
}
