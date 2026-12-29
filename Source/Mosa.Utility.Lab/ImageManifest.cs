// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text.Json;

namespace Mosa.Utility.Lab;

// An image's identity (spec 13.1): name, arch, profile, and the
// builder's build identifier when present, plus the payload file
// list (relative path + size) that staging verifies against. The
// lab computes no hashes; names and sizes are the fidelity check.
// Stored as manifest.json in the device's image/ folder.
public sealed record ImageManifest(
	string Name,
	string Arch,
	string Profile,
	string Build,
	string Form,
	string Artifact,
	IReadOnlyList<ImageManifest.FileEntry> Files)
{
	public sealed record FileEntry(string Path, long Size);

	// "image" (a disk image artifact) or "loose" (a kernel plus
	// payload files). Anything else is treated as a disk image.
	public bool IsLoose => Form == "loose";

	public string Identity => $"{Name}-{Arch}-{Profile}";

	static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		WriteIndented = true,
	};

	public static ImageManifest Load(string path)
	{
		if (!File.Exists(path))
			throw new LabException("bad-image", $"Manifest not found: {path}");

		ImageManifest manifest;

		try
		{
			manifest = JsonSerializer.Deserialize<ImageManifest>(File.ReadAllText(path), JsonOptions);
		}
		catch (JsonException exception)
		{
			throw new LabException("bad-image", $"Manifest {path} is not valid: {exception.Message}");
		}

		if (manifest == null || string.IsNullOrEmpty(manifest.Name) || string.IsNullOrEmpty(manifest.Arch))
			throw new LabException("bad-image", $"Manifest {path} must name the image and its arch.");

		return manifest with { Files = manifest.Files ?? Array.Empty<FileEntry>(), Form = manifest.Form ?? "image", Profile = manifest.Profile ?? "", Build = manifest.Build ?? "" };
	}

	public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
}
