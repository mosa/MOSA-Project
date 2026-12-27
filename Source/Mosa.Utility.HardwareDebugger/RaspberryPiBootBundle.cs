// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.HardwareDebugger;

public static class RaspberryPiBootBundle
{
	private static readonly string[] RequiredFiles =
	[
		"bootcode.bin",
		"start.elf",
		"fixup.dat",
		"config.txt",
		"bcm2710-rpi-3-b-plus.dtb",
		"bcm2710-rpi-3-b.dtb"
	];

	public static IReadOnlyList<string> Check(string tftpRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(tftpRoot);
		var root = Path.GetFullPath(tftpRoot);
		if (!Directory.Exists(root))
			throw new DirectoryNotFoundException(root);

		var missing = new List<string>();
		foreach (var name in RequiredFiles)
		{
			if (!File.Exists(Path.Combine(root, name)))
				missing.Add(name);
		}

		var configPath = Path.Combine(root, "config.txt");
		var hasUart = false;
		string kernel = null;
		if (File.Exists(configPath))
		{
			foreach (var line in File.ReadLines(configPath))
			{
				var comment = line.IndexOf('#');
				var setting = (comment < 0 ? line : line[..comment]).Trim();
				var separator = setting.IndexOf('=');
				if (separator < 0)
					continue;

				var name = setting[..separator].Trim();
				var value = setting[(separator + 1)..].Trim();
				if (name.Equals("enable_uart", StringComparison.OrdinalIgnoreCase) && value == "1")
					hasUart = true;
				else if (name.Equals("kernel", StringComparison.OrdinalIgnoreCase) && value.Length != 0)
					kernel = value;
			}
		}

		if (!hasUart)
			missing.Add("enable_uart=1");

		if (kernel != null)
		{
			var kernelPath = Path.GetFullPath(Path.Combine(root, kernel));
			var rootPrefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
			if (!kernelPath.StartsWith(rootPrefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) || !File.Exists(kernelPath))
				missing.Add(kernel);
		}
		else if (!File.Exists(Path.Combine(root, "kernel7.img")))
		{
			missing.Add("kernel7.img");
		}

		return missing;
	}

	public static void CopyKernelImage(string imagePath, string tftpRoot)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
		ArgumentException.ThrowIfNullOrWhiteSpace(tftpRoot);
		var source = Path.GetFullPath(imagePath);
		var root = Path.GetFullPath(tftpRoot);
		if (!File.Exists(source))
			throw new FileNotFoundException("ARM32 kernel image was not found.", source);
		if (!Directory.Exists(root))
			throw new DirectoryNotFoundException(root);

		var destination = Path.Combine(root, "kernel7.img");
		var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		if (source.Equals(destination, comparison))
			return;

		File.Copy(source, destination, true);
	}
}
