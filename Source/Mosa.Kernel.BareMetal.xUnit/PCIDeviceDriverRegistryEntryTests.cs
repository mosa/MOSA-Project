// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework.PCI;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class PCIDeviceDriverRegistryEntryTests
{
	[Fact]
	public void EnablesDevicesByDefaultForExistingDrivers()
	{
		var entry = new PCIDeviceDriverRegistryEntry();
		Assert.True(entry.EnableDevice);
	}

	[Fact]
	public void AllowsLpcBridgeDriversToPreserveFirmwareCommandRegister()
	{
		var entry = new PCIDeviceDriverRegistryEntry { EnableDevice = false };
		Assert.False(entry.EnableDevice);
	}
}
