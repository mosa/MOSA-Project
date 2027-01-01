// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

/// <summary>
/// Private entry-stage markers used before boot options are initialized.
/// </summary>
public static class BootProtocolMarker
{
	// QEMU's PVH loader leaves the Multiboot v1 magic in EAX, so protocol
	// selection requires a marker emitted only by the PVH entry stub.
	public const uint Pvh = 0x50564801;
}
