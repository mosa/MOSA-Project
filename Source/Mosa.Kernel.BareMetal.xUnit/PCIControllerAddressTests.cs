// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ISA;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class PCIControllerAddressTests
{
	[Theory]
	[InlineData(0, 0x19, 0, 0, 0x8000C800u)]
	[InlineData(0, 0x09, 0, 0, 0x80004800u)]
	[InlineData(0, 0x1C, 2, 0x3D, 0x8000E23Cu)]
	[InlineData(255, 31, 7, 255, 0x80FFFFFCu)]
	public void ConfigurationAddressContainsFullBusSlotAndFunction(byte bus, byte slot, byte function, byte register, uint expected)
	{
		Assert.Equal(expected, PCIController.GetIndex(bus, slot, function, register));
	}
}
