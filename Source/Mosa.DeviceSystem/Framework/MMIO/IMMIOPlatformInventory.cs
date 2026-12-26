// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;

namespace Mosa.DeviceSystem.Framework.MMIO;

/// <summary>
/// Supplies platform-described VirtIO-MMIO devices. Implementations must not probe arbitrary addresses.
/// </summary>
public interface IMMIOPlatformInventory
{
	IReadOnlyList<MMIODeviceConfiguration> GetDevices();
}
