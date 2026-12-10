// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Processor counts reported by firmware, separate from the processors currently running the OS.
/// </summary>
public static class ProcessorInformation
{
	public static bool IsAvailable { get; private set; }

	public static int FirmwareEntries { get; private set; }

	public static int FirmwareEnabled { get; private set; }

	public static void SetFirmwareCounts(int entries, int enabled)
	{
		FirmwareEntries = entries;
		FirmwareEnabled = enabled;
		IsAvailable = true;
	}
}
