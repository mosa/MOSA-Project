// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

public sealed record LimineOptions(
	string LabIp,
	int LabPort,
	string Token,
	string KernelFile,
	IReadOnlyList<string> ExtraOptions);

// The lab owns the limine.conf for its boots (spec 14.1): the
// builder's template shape (timeout, interface, one entry) plus
// the cmdline: line the builder never emits, carrying the
// connect-back values the OS reads with BootOptions.GetValue().
public static class LimineConfig
{
	public static string Generate(ImageManifest manifest, LimineOptions options)
	{
		ArgumentNullException.ThrowIfNull(manifest);
		ArgumentNullException.ThrowIfNull(options);

		var protocol = manifest.Platform is "x64" or "arm64" ? "limine" : "multiboot2";
		var cmdline = $"lab-ip={options.LabIp} lab-port={options.LabPort}";

		if (options.Token != null)
			cmdline += $" lab-token={options.Token}";

		if (options.ExtraOptions != null && options.ExtraOptions.Count > 0)
			cmdline += " " + string.Join(" ", options.ExtraOptions);

		return $"""
			timeout: 0
			interface_resolution: 640x480
			interface_branding: Managed Operating System Alliance
			/{manifest.Name}
			    protocol: {protocol}
			    path: boot():/{options.KernelFile}
			    cmdline: {cmdline}
			""";
	}
}
