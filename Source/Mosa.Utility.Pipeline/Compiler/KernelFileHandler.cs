// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.Compiler;

/// <summary>
/// The head of the pipeline's default handler (temporary integration
/// step T1): builds the kernel container from the loose kernel file —
/// the kernel and platform pairs, and the kernel as a file, held as a
/// reference to the loose file. The platform is the explicit value when
/// given; otherwise it is taken from the kernel's filename, which
/// contains the platform name (x86, x64, arm32, or arm64).
/// </summary>
public sealed class KernelFileHandler : ContainerHandler
{
	private static readonly string[] Platforms = ["arm32", "arm64", "x86", "x64"];

	private readonly string kernelPath;
	private readonly string platform;

	public KernelFileHandler(string kernelPath, string platform = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(kernelPath);

		if (!File.Exists(kernelPath))
			throw new FileNotFoundException($"The kernel file '{kernelPath}' does not exist.", kernelPath);

		this.kernelPath = kernelPath;
		this.platform = platform;
	}

	public override void Apply(VirtualContainer container)
	{
		var fileName = Path.GetFileName(kernelPath);

		container.Add("kernel", fileName);
		container.Add("platform", platform ?? PlatformFromFileName(fileName));
		container.Add(VirtualFile.FromFile(fileName, kernelPath));
	}

	internal static string PlatformFromFileName(string fileName)
	{
		string found = null;
		var foundAt = int.MaxValue;

		foreach (var candidate in Platforms)
		{
			var at = fileName.IndexOf(candidate, StringComparison.OrdinalIgnoreCase);

			if (at >= 0 && at < foundAt)
			{
				found = candidate;
				foundAt = at;
			}
		}

		return found ?? throw new InvalidOperationException(
			$"The platform cannot be determined from the kernel filename '{fileName}': it contains none of {string.Join(", ", Platforms)}. Provide the platform explicitly (the -platform option).");
	}
}
