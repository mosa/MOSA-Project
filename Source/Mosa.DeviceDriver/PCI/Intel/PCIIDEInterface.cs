// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;

namespace Mosa.DeviceDriver.PCI.Intel;

// PCI ISA IDE Xcelerator (PIIX4)
//http://www.intel.com/assets/pdf/datasheet/290562.pdf

/// <summary>
/// Identifies the PIIX4 IDE PCI function. Legacy compatibility-mode channels are handled by the ISA IDE drivers; native PCI IDE
/// and bus-master DMA operation are not implemented.
/// </summary>
//[PCIDeviceDriver(VendorID = 0x8086, DeviceID = 0x7010, Platforms = PlatformArchitecture.X86AndX64)]
//Base Class Code: 01h=Mass storage device.
//Sub-Class Code: 01h=IDE controller.
//Programming Interface: 80h= Capable of IDE bus master operation.
public class PCIIDEInterface : BaseDeviceDriver
{
	public override void Initialize() => Device.Name = "PIIX4 IDE (unsupported native mode)";

	public override void Probe() => Device.Status = DeviceStatus.Disabled;
}
