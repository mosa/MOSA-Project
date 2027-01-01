// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Identifies the firmware/direct-boot protocol used for the current image.
/// </summary>
public enum BootProtocol
{
	None,
	MultibootV1,
	MultibootV2,
	Pvh,
	LinuxX64,
	Limine,
}
