// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Utility.Launcher;

/// <summary>
/// Validates the currently supported QEMU microvm profile and emits its required
/// machine/transport arguments. Only PVH single-vCPU x86 is supported until MB1/AP entry exists.
/// The explicit boot capability prevents normal PC firmware with similar fw_cfg values from
/// being mistaken for this interrupt route.
/// </summary>
internal static class QemuMicrovmSettings
{
	public static bool IsMicrovm(Mosa.Utility.Configuration.MosaSettings settings)
		=> string.Equals(settings.EmulatorMachine, "microvm", StringComparison.OrdinalIgnoreCase);

	public static void Validate(Mosa.Utility.Configuration.MosaSettings settings)
	{
		var microvm = IsMicrovm(settings);
		var mmioNetwork = string.Equals(settings.EmulatorNetwork, "virtio-net-mmio", StringComparison.OrdinalIgnoreCase);
		if (!microvm && !mmioNetwork)
			return;
		if (!microvm)
			throw new NotSupportedException("virtio-net-mmio requires the microvm machine");
		if (!string.Equals(settings.Platform, "x86", StringComparison.OrdinalIgnoreCase) ||
			!string.Equals(settings.ImageFormat, "bin", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("MOSA microvm launch currently requires an x86 direct-kernel BIN image");
		if (!string.Equals(settings.ImageFirmware, "bios", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("MOSA microvm direct-kernel launch requires BIOS firmware");
		var protocol = settings.MultibootVersion;
		if (!string.Equals(protocol, "pvh", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("MOSA microvm launch currently requires PVH");
		if (settings.EmulatorCores != 1)
			throw new NotSupportedException("MOSA microvm launch currently requires exactly one virtual CPU until MB1/PVH AP entry exists");
		if (!string.Equals(settings.EmulatorNetwork, "none", StringComparison.OrdinalIgnoreCase) && !mmioNetwork)
			throw new NotSupportedException("MOSA microvm launch requires virtio-net-mmio or no network device");
		var graphics = settings.EmulatorGraphics;
		if (!string.Equals(graphics, "none", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("MOSA microvm does not support PCI VGA graphics; use emulator graphics none");
	}

	public const string RequiredKernelOptions = "secondary-processors=0,microvm-legacy-timer=1";

	public static string GetKernelCommandLine(Mosa.Utility.Configuration.MosaSettings settings, string commandLine)
	{
		if (!IsMicrovm(settings))
			return commandLine;
		Validate(settings);
		var options = RequiredKernelOptions;
		if (string.IsNullOrWhiteSpace(commandLine))
			return options;
		if (commandLine.Contains("secondary-processors=") || commandLine.Contains("microvm-legacy-timer="))
			throw new NotSupportedException("MOSA microvm manages secondary-processors and microvm-legacy-timer boot options");
		return commandLine + "," + options;
	}

	public static string GetMachineArguments(Mosa.Utility.Configuration.MosaSettings settings)
	{
		Validate(settings);
		if (!IsMicrovm(settings))
			return string.Empty;
		var arguments = "-M microvm,acpi=off,pic=on,pit=on,rtc=on";
		if (string.Equals(settings.EmulatorNetwork, "virtio-net-mmio", StringComparison.OrdinalIgnoreCase))
			arguments += " -global virtio-mmio.force-legacy=off";
		return arguments + " ";
	}
}
