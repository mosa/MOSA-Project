// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Framework.MMIO;

/// <summary>
/// Reads the identity of a platform-described MMIO device through a platform-specific mechanism.
/// Implementations must access only the supplied, validated inventory region.
/// </summary>
public interface IMMIODeviceIdentityReader
{
	bool TryReadIdentity(MMIODeviceConfiguration configuration, out uint deviceID, out uint vendorID);
}
