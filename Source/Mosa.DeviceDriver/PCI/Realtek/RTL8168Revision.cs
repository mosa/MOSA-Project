// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.Realtek;

internal static class RTL8168Revision
{
	internal const ushort VendorId = 0x10EC;
	internal const ushort DeviceId = 0x8168;

	internal static bool IsRTL8111H(ushort vendorId, ushort deviceId, uint transmitConfiguration)
		=> vendorId == VendorId && deviceId == DeviceId && transmitConfiguration != uint.MaxValue
			&& ((transmitConfiguration >> 20) & 0x7CF) == 0x541;
}
