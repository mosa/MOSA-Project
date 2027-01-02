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
	public const string FileName = "limine.conf";

	// ARM64 still boots with Limine v4, which reads a different file in a different format.
	public const string V4FileName = "limine.cfg";

	public static string FileNameFor(string config) => config.StartsWith("TIMEOUT=", StringComparison.Ordinal) ? V4FileName : FileName;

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

		if (manifest.Platform == "arm64")
		{
			return $"""
				TIMEOUT=0
				INTERFACE_RESOLUTION=640x480
				INTERFACE_BRANDING=Managed Operating System Alliance
				:{manifest.Name}
				PROTOCOL={protocol}
				KERNEL_PATH=boot:///{options.KernelFile}
				CMDLINE={cmdline}
				""";
		}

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
