// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;

namespace Mosa.Utility.Lab;

// An image's identity (spec 13.1): name, platform, profile, and the
// builder's build identifier when present, plus the payload file
// list (relative path + size) that staging verifies against. The
// lab computes no hashes; names and sizes are the fidelity check.
// Stored as manifest.txt in the device's image/ folder, one
// key=value per line.
public sealed record ImageManifest(
	string Name,
	string Platform,
	string Profile,
	string Build,
	string Form,
	string Artifact,
	IReadOnlyList<ImageManifest.FileEntry> Files)
{
	public const string FileName = "manifest.txt";

	public const string BuildFileName = "build-manifest.txt";

	// Anything larger is a disk image or kernel, not a manifest.
	private const long MaximumLength = 1024 * 1024;

	public sealed record FileEntry(string Path, long Size);

	// Only meaningful for a build manifest (form=build).
	public string Home { get; init; }

	public string Firmware { get; init; }

	public string FileSystem { get; init; }

	public string VolumeLabel { get; init; }

	public int BlockCount { get; init; }

	public string KernelFile { get; init; }

	// "image" (a disk image artifact) or "loose" (a kernel plus
	// payload files). Anything else is treated as a disk image.
	public bool IsLoose => Form == "loose";

	public string Identity => $"{Name}-{Platform}-{Profile}";

	public static ImageManifest Load(string path)
	{
		if (!File.Exists(path))
			throw new LabException("bad-image", $"Manifest not found: {path}");

		if (new FileInfo(path).Length > MaximumLength)
			throw new LabException("bad-image", $"Manifest {path} is not valid: it is too large.");

		var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var files = new List<FileEntry>();
		var lineNumber = 0;

		foreach (var raw in File.ReadLines(path))
		{
			lineNumber++;
			var line = raw.Trim();

			if (line.Length == 0 || line.StartsWith('#'))
				continue;

			var at = line.IndexOf('=');

			if (at <= 0)
				throw Invalid("expected key=value");

			var key = line[..at].Trim();
			var value = line[(at + 1)..].Trim();

			if (!key.Equals("file", StringComparison.OrdinalIgnoreCase))
			{
				values[key] = value;
				continue;
			}

			// file=<path>[,<size>]
			var comma = value.LastIndexOf(',');
			var size = 0L;

			if (comma >= 0 && !long.TryParse(value[(comma + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out size))
				throw Invalid("expected file=<path>,<size>");

			files.Add(new FileEntry(comma < 0 ? value : value[..comma].Trim(), size));
		}

		string Value(string key, string fallback) => values.TryGetValue(key, out var value) && value.Length > 0 ? value : fallback;

		var name = Value("name", null);
		var platform = values.ContainsKey("platform") ? Value("platform", null) : Value("arch", null);

		if (name == null || platform == null)
			throw new LabException("bad-image", $"Manifest {path} must name the image and its platform.");

		var blockCount = 0;

		if (Value("blockCount", null) is { } blocks && !int.TryParse(blocks, NumberStyles.None, CultureInfo.InvariantCulture, out blockCount))
			throw new LabException("bad-image", $"Manifest {path} is not valid: blockCount must be a number.");

		return new ImageManifest(name, platform, Value("profile", ""), Value("build", ""), Value("form", "image"), Value("artifact", null), files)
		{
			Home = Value("home", null),
			Firmware = Value("firmware", null),
			FileSystem = Value("fileSystem", null),
			VolumeLabel = Value("volumeLabel", null),
			BlockCount = blockCount,
			KernelFile = Value("kernel", null),
		};

		LabException Invalid(string message) => new("bad-image", $"Manifest {path} is not valid: line {lineNumber}: {message}.");
	}

	public void Save(string path)
	{
		var lines = new List<string>
		{
			$"name={Name}",
			$"platform={Platform}",
			$"profile={Profile}",
			$"build={Build}",
			$"form={Form}",
		};

		if (!string.IsNullOrEmpty(Artifact))
			lines.Add($"artifact={Artifact}");

		if (!string.IsNullOrEmpty(KernelFile))
			lines.Add($"kernel={KernelFile}");

		lines.AddRange(Files.Select(file => $"file={file.Path},{file.Size.ToString(CultureInfo.InvariantCulture)}"));

		File.WriteAllLines(path, lines);
	}
}
