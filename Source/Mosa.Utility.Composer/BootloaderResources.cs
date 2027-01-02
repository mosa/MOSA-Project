// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer;

public static class BootloaderResources
{
	private static readonly string[] resourceNames =
	{
		"Pxe.BOOTX64.EFI",
		"Pxe.BOOTAA64.EFI",
		"Pxe.limine-bios-pxe.bin",
		"Limine.limine-bios.sys",
		"Limine.BOOTX64.EFI",
	};

	public static Stream Open(string logicalName)
	{
		if (Array.IndexOf(resourceNames, logicalName) < 0)
			throw new ArgumentException($"Unknown bootloader resource '{logicalName}'. Supported resources: {string.Join(", ", resourceNames)}.", nameof(logicalName));

		return typeof(BootloaderResources).Assembly.GetManifestResourceStream(logicalName)
			?? throw new InvalidOperationException($"Bootloader resource '{logicalName}' is missing from the Composer assembly.");
	}
}
