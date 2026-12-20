// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

[NoSafePoint]
public static class MonitorSupport
{
	// Kernels provide a stable nonzero thread token and a contention scheduling hook.
	public static uint GetCurrentOwner() => 1;

	public static void OnAcquired(uint owner)
	{ }

	public static void OnReleased(uint owner)
	{ }

	public static void OnContention()
	{ }
}
