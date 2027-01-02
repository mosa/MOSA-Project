// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;

namespace Mosa.Utility.Composer.Compiler;

/// <summary>
/// The head of the chain's default handler: builds the kernel container
/// from a loose kernel file, determining its platform from the ELF
/// header. An explicitly supplied platform is advisory; a mismatch is
/// reported as a warning and the ELF platform is used.
/// </summary>
public sealed class KernelFileHandler : ContainerHandler
{
	private const int ElfMachineOffset = 18;
	private const int ElfHeaderBytesRequired = ElfMachineOffset + sizeof(ushort);
	private static readonly byte[] ElfMagic = [0x7F, (byte)'E', (byte)'L', (byte)'F'];

	private readonly string kernelPath;
	private readonly string platform;
	private IReadOnlyList<string> warnings = Array.Empty<string>();

	public KernelFileHandler(string kernelPath, string platform = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(kernelPath);

		if (!File.Exists(kernelPath))
			throw new FileNotFoundException($"The kernel file '{kernelPath}' does not exist.", kernelPath);

		this.kernelPath = kernelPath;
		this.platform = platform;
	}

	public IReadOnlyList<string> Warnings => warnings;

	public override void Apply(VirtualContainer container)
	{
		var fileName = Path.GetFileName(kernelPath);
		var detectedPlatform = PlatformFromElfHeader(kernelPath);

		container.Add("kernel", fileName);

		if (detectedPlatform != null)
		{
			container.Add("platform", detectedPlatform);

			if (platform != null && !platform.Equals(detectedPlatform, StringComparison.OrdinalIgnoreCase))
				warnings = [$"The supplied platform '{platform}' does not match the kernel ELF platform '{detectedPlatform}'; using '{detectedPlatform}'."];
			else
				warnings = Array.Empty<string>();
		}
		else
		{
			warnings = Array.Empty<string>();
		}

		var file = VirtualFile.FromFile(fileName, kernelPath);
		container.Add(file);
		var noteWarnings = warnings.ToList();
		ApplyNotes(container, file, noteWarnings);
		warnings = noteWarnings;
	}

	internal static void ApplyNotes(VirtualContainer container, VirtualFile file, ICollection<string> warnings)
	{
		using var stream = file.OpenRead();
		var notes = ElfKernelNotes.Read(stream);

		Apply("generation", notes.HasGenerationNote, notes.Generation);
		Apply("buildid", notes.HasBuildId, notes.BuildId);

		void Apply(string key, bool present, string value)
		{
			if (!present)
				return;

			var supplied = container.GetValue(key);

			if (value == null)
			{
				container.RemoveNameValue(key);
				return;
			}

			if (supplied != null && !supplied.Equals(value, StringComparison.OrdinalIgnoreCase))
				warnings.Add($"The package {key} '{supplied}' does not match the kernel ELF {key} '{value}'; using '{value}'.");

			container.Add(key, value);
		}
	}

	private static string PlatformFromElfHeader(string path)
	{
		using var stream = File.OpenRead(path);
		Span<byte> header = stackalloc byte[ElfHeaderBytesRequired];
		var bytesRead = 0;

		while (bytesRead < header.Length)
		{
			var read = stream.Read(header[bytesRead..]);

			if (read == 0)
				return null;

			bytesRead += read;
		}

		if (!header[..ElfMagic.Length].SequenceEqual(ElfMagic) || header[5] is not (1 or 2))
			return null;

		var machine = header[5] == 1
			? BinaryPrimitives.ReadUInt16LittleEndian(header[ElfMachineOffset..])
			: BinaryPrimitives.ReadUInt16BigEndian(header[ElfMachineOffset..]);

		return machine switch
		{
			3 => "x86",
			62 => "x64",
			40 => "arm32",
			183 => "arm64",
			243 => "riscv64",
			_ => null
		};
	}
}
