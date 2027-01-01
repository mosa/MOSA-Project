// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.Intel;

/// <summary>
/// Intel 82545EM PCI Ethernet controller, using the compatible e1000 descriptor interface.
/// </summary>
public sealed class IntelEthernetController82545EM : IntelEthernetController82540EM
{
	public override void Initialize()
	{
		base.Initialize();
		Device.Name = "Intel82545EM";
	}
}
