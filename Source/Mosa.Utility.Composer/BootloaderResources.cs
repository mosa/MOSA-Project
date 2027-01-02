// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.BootImage;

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
		"Limine.limine-bios-hdd.bin",
	};

	public static Stream Open(string logicalName)
	{
		if (Array.IndexOf(resourceNames, logicalName) < 0)
			throw new ArgumentException($"Unknown bootloader resource '{logicalName}'. Supported resources: {string.Join(", ", resourceNames)}.", nameof(logicalName));

		if (logicalName == "Limine.limine-bios-hdd.bin")
			return typeof(LimineV12).Assembly.GetManifestResourceStream("Mosa.Utility.BootImage.limine-v12-bios-hdd.bin")
				?? throw new InvalidOperationException("The embedded Limine BIOS disk bootcode is missing from the BootImage assembly.");

		return typeof(BootloaderResources).Assembly.GetManifestResourceStream(logicalName)
			?? throw new InvalidOperationException($"Bootloader resource '{logicalName}' is missing from the Composer assembly.");
	}
}
