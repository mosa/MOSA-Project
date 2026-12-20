// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.Intel;

/// <summary>
/// Intel 82574L E1000E PCI Ethernet controller.
/// </summary>
public sealed class IntelEthernetController82574L : IntelEthernetController82540EM
{
	public override void Initialize()
	{
		base.Initialize();
		Device.Name = "Intel82574L (E1000E)";
	}
}
