// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.GC;

/// <summary>
/// Controls the x86/x64 GC polling page. The caller must serialize changes and
/// must not unmap it until the GC page-fault handler is installed.
/// </summary>
[Mosa.Runtime.NoSafePoint]
public static class GCPollPage
{
	public const uint Address = 0x1000;

	public const uint Size = 0x1000;

	/// <summary>
	/// Restores access to the identity-mapped polling page on the current CPU.
	/// Returns false when the platform or mapping is unsupported.
	/// </summary>
	public static bool Map() => Platform.PageTable.SetGCPollPagePresent(true);

	/// <summary>
	/// Makes the polling page inaccessible on the current CPU.
	/// Returns false when the platform or mapping is unsupported.
	/// </summary>
	public static bool Unmap() => Platform.PageTable.SetGCPollPagePresent(false);
}
