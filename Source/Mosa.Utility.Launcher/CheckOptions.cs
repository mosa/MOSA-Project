// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;

namespace Mosa.Utility.Launcher;

public static class CheckOptions
{
	public static string Verify(MosaSettings settings)
	{
		if (settings.Platform is not ("x86" or "x64" or "ARM32" or "RISCV64"))
			return $"Platform not supported: {settings.Platform}";
		if (settings.Platform == "RISCV64" && !settings.Emulator.Equals("qemu", System.StringComparison.OrdinalIgnoreCase))
			return "RISCV64 currently supports only QEMU";

		return settings.Emulator switch
		{
			"bochs" when settings.ImageFormat == "vdi" => "Bochs does not support the VDI image format",
			"bochs" when settings.ImageFormat == "vmdk" => "Bochs does not support the VMDK image format",
			"vmware" when settings.ImageFormat == "img" => "VMware Workstation does not support the IMG image format",
			"vmware" when settings.ImageFormat == "vdi" => "VMware Workstation does not support the VHD image format",
			"virtualbox" when settings.ImageFormat == "img" => "VirtualBox does not support the IMG file format",
			_ => null,
		};
	}
}
