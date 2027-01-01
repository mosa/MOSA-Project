// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class AcpiStructureTests
{
	[Fact]
	public void IoApicReadsFull32BitFields()
	{
		HostMemory.Write32(0x1004, 0xFEC00000);
		HostMemory.Write32(0x1008, 0x12345678);
		var entry = new IOAPICEntry(new Pointer(0x1000));
		Assert.Equal(12u, IOAPICEntry.Size);
		Assert.Equal(0xFEC00000u, entry.ApicAddress);
		Assert.Equal(0x12345678u, entry.GlobalSystemInterruptBase);
	}

	[Fact]
	public void LongLocalApicReads64BitAddressAtOffsetFour()
	{
		HostMemory.Write64(0x2004, 0x00000001FEE00000UL);
		var entry = new LongLocalAPICEntry(new Pointer(0x2000));
		Assert.Equal(12u, LongLocalAPICEntry.Size);
		Assert.Equal(0x00000001FEE00000UL, entry.ApicAddress);
	}

	[Fact]
	public void LegacyRsdpSizeIsTwentyBytes()
	{
		HostMemory.Write32(0x3010, 0x12345000);
		var descriptor = new RSDPDescriptor(new Pointer(0x3000));
		Assert.Equal(20u, RSDPDescriptor.Size);
		Assert.Equal(0x12345000u, descriptor.RsdtAddress.ToUInt32());
	}

	[Fact]
	public void StandardHeaderReadsCreatorIdFromField()
	{
		HostMemory.Write32(0x4000 + ACPISDTHeader.Offset.CreatorID, 0x41424344);
		var header = new ACPISDTHeader(new Pointer(0x4000));
		Assert.Equal(0x41424344u, header.CreatorID);
	}
}
