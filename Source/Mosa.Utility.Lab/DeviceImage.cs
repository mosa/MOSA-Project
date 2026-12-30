// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using System.Text.Json;
using Mosa.Compiler.Common;
using Mosa.Utility.BootImage;

namespace Mosa.Utility.Lab;

// A device's one current image (spec 13.1): the filed artifact,
// manifest.json, and - for loose sets - the files/ payload, all in
// <device>/image/. The filed image is never modified in place and
// never booted; the lab boots only the staged instance copy.
public sealed class DeviceImage
{
	// The loose-set kernel's name in a serve root (spec 13.2).
	public const string LooseKernelName = "mosa.bin";

	private DeviceImage(ImageManifest manifest, string artifactName, long size)
	{
		Manifest = manifest;
		ArtifactName = artifactName;
		Size = size;
	}

	public ImageManifest Manifest { get; }

	public string ArtifactName { get; }

	public long Size { get; }

	public string Identity => Manifest.Identity;

	public static string ImageFolder(string deviceFolder) => Path.Combine(deviceFolder, "image");

	// The device's filed image, or null when none is filed.
	public static DeviceImage Load(string deviceFolder)
	{
		var folder = ImageFolder(deviceFolder);
		var manifestPath = Path.Combine(folder, "manifest.json");

		if (!File.Exists(manifestPath))
			return null;

		var manifest = ImageManifest.Load(manifestPath);
		var artifactName = ResolveArtifactName(folder, manifest);

		if (artifactName == null)
			throw new LabException("bad-image", $"The filed image in {folder} has no artifact file.");

		return new DeviceImage(manifest, artifactName, new FileInfo(Path.Combine(folder, artifactName)).Length);
	}

	private static string ResolveArtifactName(string imageFolder, ImageManifest manifest)
	{
		if (!string.IsNullOrEmpty(manifest.Artifact) && File.Exists(Path.Combine(imageFolder, manifest.Artifact)))
			return manifest.Artifact;

		var candidates = Directory.EnumerateFiles(imageFolder)
			.Select(Path.GetFileName)
			.Where(name => name != "manifest.json")
			.ToList();

		return candidates.Count == 1 ? candidates[0] : null;
	}

	// Filing (protocol 4.1): copies the artifact and manifest into
	// the device's image/ folder, replacing any previous image.
	// imagePath is a file (disk image or kernel) or a folder
	// holding the artifact, manifest.json, and files/ payload.
	// The source is never modified or deleted.
	public static DeviceImage FileInto(string deviceFolder, string imagePath, string manifestPath, string deviceArch = null)
	{
		// The standard composition (spec 13.3): a bare
		// mosa.bin with no manifest is composed, not filed.
		if (StandardImage.IsBareKernel(imagePath, manifestPath))
			return StandardImage.ComposeAndFile(deviceFolder, imagePath, deviceArch);

		// The script form (spec 13.3): the "image" is a build
		// script - the image builder composes the disk image
		// from the script's specification and layout.
		if (manifestPath != null && CompositionScript.LooksLikeScript(manifestPath))
			return ComposeScript(deviceFolder, manifestPath);

		if (File.Exists(imagePath) && CompositionScript.LooksLikeScript(imagePath))
			return ComposeScript(deviceFolder, imagePath);

		// V2 build form (spec 13.3): the "image" is a build
		// manifest - the lab composes the disk image itself.
		var buildManifest = FindBuildManifest(imagePath, manifestPath);

		if (buildManifest != null)
			return ComposeAndFile(deviceFolder, buildManifest);

		var sourceIsFolder = Directory.Exists(imagePath);

		if (!sourceIsFolder && !File.Exists(imagePath))
			throw new LabException("bad-value", $"Image path does not exist on the lab's filesystem: {imagePath}");

		// A folder carrying a build script composes from it -
		// the shape an uploaded script build arrives in.
		if (sourceIsFolder && manifestPath == null && File.Exists(Path.Combine(imagePath, "build.script")))
			return ComposeScript(deviceFolder, Path.Combine(imagePath, "build.script"));

		var manifestFile = manifestPath ?? (sourceIsFolder
			? Path.Combine(imagePath, "manifest.json")
			: Path.Combine(Path.GetDirectoryName(Path.GetFullPath(imagePath)), "manifest.json"));

		var manifest = ImageManifest.Load(manifestFile);
		var artifactName = manifest.Artifact;

		if (string.IsNullOrEmpty(artifactName))
			artifactName = sourceIsFolder ? ResolveArtifactName(imagePath, manifest) : Path.GetFileName(imagePath);

		if (string.IsNullOrEmpty(artifactName))
			throw new LabException("bad-image", "The manifest does not name an artifact, and none can be inferred.");

		var artifactSource = sourceIsFolder ? Path.Combine(imagePath, artifactName) : imagePath;

		if (!File.Exists(artifactSource))
			throw new LabException("bad-image", $"Artifact not found: {artifactSource}");

		var folder = ImageFolder(deviceFolder);
		var staging = folder + ".new";

		if (Directory.Exists(staging))
			Directory.Delete(staging, true);

		Directory.CreateDirectory(staging);
		File.Copy(artifactSource, Path.Combine(staging, artifactName));
		manifest.Save(Path.Combine(staging, "manifest.json"));

		if (sourceIsFolder)
		{
			var payload = Path.Combine(imagePath, "files");

			if (Directory.Exists(payload))
				CopyTree(payload, Path.Combine(staging, "files"));
		}

		if (Directory.Exists(folder))
			Directory.Delete(folder, true);

		Directory.Move(staging, folder);

		return Load(deviceFolder);
	}

	// The arch ceiling table (spec 13.4): the device's arch= is a
	// capability ceiling, checked at stage time. ARM is exact.
	public bool MatchesArch(string deviceArch) => deviceArch switch
	{
		"x64" => Manifest.Arch is "x64" or "x86",
		"x86" => Manifest.Arch is "x86",
		"arm64" => Manifest.Arch is "arm64",
		"arm32" => Manifest.Arch is "arm32",
		_ => deviceArch == Manifest.Arch,
	};

	// Builds the instance copy (spec 13.2): the only thing the lab
	// ever boots. Loose sets lay out the serve root (kernel as
	// mosa.bin, payload at relative paths, the lab's limine.conf).
	// A disk image is copied whole and the generated limine.conf
	// is embedded inside the copy (DiskImageLimine); if the
	// image's file system cannot be mounted, the config travels
	// beside the copy instead and LimineEmbedded says so, with
	// the reason in LimineNote.
	public ImageInstance Stage(string deviceFolder, string limineText)
	{
		var imageFolder = ImageFolder(deviceFolder);
		var instanceFolder = Path.Combine(deviceFolder, "instance");

		if (Directory.Exists(instanceFolder))
			Directory.Delete(instanceFolder, true);

		Directory.CreateDirectory(instanceFolder);

		if (Manifest.IsLoose)
		{
			var payload = Path.Combine(imageFolder, "files");
			var verified = 0;

			foreach (var entry in Manifest.Files)
			{
				var source = Path.Combine(payload, entry.Path);

				if (!File.Exists(source) || new FileInfo(source).Length != entry.Size)
					throw new LabException("bad-image", $"Payload file {entry.Path} is missing or its size differs from the manifest.");

				var target = Path.Combine(instanceFolder, entry.Path);
				Directory.CreateDirectory(Path.GetDirectoryName(target));
				File.Copy(source, target);
				verified++;
			}

			File.Copy(Path.Combine(imageFolder, ArtifactName), Path.Combine(instanceFolder, LooseKernelName));
			File.WriteAllText(Path.Combine(instanceFolder, "limine.conf"), limineText);

			return new ImageInstance(instanceFolder, Path.Combine(instanceFolder, LooseKernelName), true, verified);
		}

		var artifactTarget = Path.Combine(instanceFolder, ArtifactName);
		File.Copy(Path.Combine(imageFolder, ArtifactName), artifactTarget);

		if (DiskImageLimine.TryEmbed(artifactTarget, limineText, out var note))
			return new ImageInstance(instanceFolder, artifactTarget, true, 0);

		File.WriteAllText(Path.Combine(instanceFolder, "limine.conf"), limineText);
		return new ImageInstance(instanceFolder, artifactTarget, false, 0, $"limine.conf could not be embedded ({note}); it travels beside the image copy.");
	}

	// A build manifest, when either the image path or the
	// manifest path names one (form=build). Probing only: a
	// file that does not parse as a manifest is not one.
	private static string FindBuildManifest(string imagePath, string manifestPath)
	{
		foreach (var candidate in new[] { manifestPath, imagePath })
		{
			if (candidate == null || !File.Exists(candidate))
				continue;

			try
			{
				if (ImageManifest.Load(candidate).Form == "build")
					return candidate;
			}
			catch (Exception)
			{
				// Not a manifest at all - the ordinary path decides.
			}
		}

		return null;
	}

	// The payload names a build manifest lists, in order
	// (used to assemble an uploaded build).
	public static List<string> BuildPayloadNames(string buildManifestPath)
	{
		using var document = JsonDocument.Parse(File.ReadAllText(buildManifestPath));
		var names = new List<string>();

		foreach (var entry in document.RootElement.GetProperty("files").EnumerateArray())
			names.Add(entry.GetProperty("path").GetString());

		return names;
	}

	// Composition (spec 13.3): the build manifest lists payload
	// files by paths relative to its home folder (its own
	// folder, or the manifest's "home"); the lab generates the
	// limine.conf - the one file whose source is the lab - and
	// hands manifest + config to the MOSA image builder, which
	// builds the disk image from scratch as the device's image.
	// The composed artifact's embedded config is a placeholder
	// in the same sense the builder's own is: staging
	// regenerates it per run, with the run's token.
	private static DeviceImage ComposeAndFile(string deviceFolder, string buildManifestPath)
	{
		using var document = JsonDocument.Parse(File.ReadAllText(buildManifestPath));
		var root = document.RootElement;

		string Required(string key) => root.TryGetProperty(key, out var value) && value.GetString() is { } text && text.Length > 0
			? text
			: throw new LabException("bad-image", $"Build manifest {buildManifestPath} is missing \"{key}\".");
		string Optional(string key, string fallback) => root.TryGetProperty(key, out var value) && value.GetString() is { } text && text.Length > 0 ? text : fallback;

		var name = Required("name");
		var arch = Required("arch");
		var profile = Optional("profile", "Default");
		var build = Optional("build", "");
		var manifestFolder = Path.GetDirectoryName(Path.GetFullPath(buildManifestPath));
		var home = Optional("home", manifestFolder);

		if (!Path.IsPathRooted(home))
			home = Path.GetFullPath(Path.Combine(manifestFolder, home));

		var firmware = "bios";
		var fileSystem = "FAT32";
		var volumeLabel = "MOSA";
		var blockCount = 0;

		if (root.TryGetProperty("image", out var imageElement))
		{
			if (imageElement.TryGetProperty("firmware", out var firmwareValue) && firmwareValue.GetString() is { } firmwareText)
				firmware = firmwareText;

			if (imageElement.TryGetProperty("fileSystem", out var fileSystemValue) && fileSystemValue.GetString() is { } fileSystemText)
				fileSystem = fileSystemText;

			if (imageElement.TryGetProperty("volumeLabel", out var labelValue) && labelValue.GetString() is { } labelText)
				volumeLabel = labelText;

			if (imageElement.TryGetProperty("blockCount", out var blocksValue) && blocksValue.TryGetInt32(out var blocks))
				blockCount = blocks;
		}

		var artifactName = Sanitize(name) + ".img";
		var identity = new ImageManifest(name, arch, profile, build, "image", artifactName, Array.Empty<ImageManifest.FileEntry>());
		var limine = LimineConfig.Generate(identity, new LimineOptions("0.0.0.0", 0, null, artifactName, null));

		var includes = new List<IncludeFile>();

		foreach (var payloadName in BuildPayloadNames(buildManifestPath))
		{
			var payloadPath = Path.Combine(home, payloadName);

			if (!File.Exists(payloadPath))
				throw new LabException("bad-image", $"Build manifest payload not found: {payloadPath}");

			includes.Add(new IncludeFile(payloadPath));
		}

		includes.Add(new IncludeFile("limine.conf", Encoding.UTF8.GetBytes(limine)));

		var folder = ImageFolder(deviceFolder);
		var staging = folder + ".new";

		if (Directory.Exists(staging))
			Directory.Delete(staging, true);

		Directory.CreateDirectory(staging);

		Generator.Create(new BootImageOptions
		{
			DiskImageFileName = Path.Combine(staging, artifactName),
			ImageFirmware = string.Equals(firmware, "uefi", StringComparison.OrdinalIgnoreCase) ? ImageFirmware.Uefi : ImageFirmware.Bios,
			FileSystem = Enum.Parse<Mosa.Utility.BootImage.FileSystem>(fileSystem, true),
			VolumeLabel = volumeLabel,
			BlockCount = (uint)(blockCount > 0 ? blockCount : 69632),
			IncludeFiles = includes,
		});

		identity.Save(Path.Combine(staging, "manifest.json"));
		File.Copy(buildManifestPath, Path.Combine(staging, "build-manifest.json"));

		if (Directory.Exists(folder))
			Directory.Delete(folder, true);

		Directory.Move(staging, folder);

		return Load(deviceFolder);
	}

	// Script composition (spec 13.3): parse the build script,
	// inject what the image builder owns (the generated
	// limine.conf and the boot binary for the script's table
	// kind), compose, and file the result with the script and
	// its build report kept alongside for provenance.
	private static DeviceImage ComposeScript(string deviceFolder, string scriptPath)
	{
		var script = CompositionScript.Parse(scriptPath);
		var artifactName = Sanitize(script.Name) + ".img";
		var identity = new ImageManifest(script.Name, script.Arch, script.Profile, script.Build, "image", artifactName, Array.Empty<ImageManifest.FileEntry>());

		var injections = new Dictionary<string, byte[]>
		{
			["limine.conf"] = Encoding.UTF8.GetBytes(LimineConfig.Generate(identity, new LimineOptions("0.0.0.0", 0, null, "kernel.bin", null))),
		};

		switch (script.Boot)
		{
			case BootKind.Mbr:
				injections["limine-bios.sys"] = StandardImage.Resource("Limine.limine-bios.sys");
				break;

			case BootKind.Gpt:
				injections[script.Arch == "arm64" ? "EFI/BOOT/BOOTAA64.EFI" : "EFI/BOOT/BOOTX64.EFI"] =
					StandardImage.Resource(script.Arch == "arm64" ? "Pxe.BOOTAA64.EFI" : "Pxe.BOOTX64.EFI");
				break;
		}

		var folder = ImageFolder(deviceFolder);
		var staging = folder + ".new";

		if (Directory.Exists(staging))
			Directory.Delete(staging, true);

		Directory.CreateDirectory(staging);

		var report = ImageComposer.Compose(script, Path.Combine(staging, artifactName), injections);
		identity.Save(Path.Combine(staging, "manifest.json"));
		File.Copy(scriptPath, Path.Combine(staging, "build.script"));
		File.WriteAllLines(Path.Combine(staging, "build-report.txt"), report);

		if (Directory.Exists(folder))
			Directory.Delete(folder, true);

		Directory.Move(staging, folder);

		return Load(deviceFolder);
	}

	private static string Sanitize(string name)
	{
		var builder = new StringBuilder();

		foreach (var character in name)
			builder.Append(char.IsLetterOrDigit(character) || character is '.' or '-' or '_' ? character : '-');

		return builder.ToString();
	}

	internal static void CopyTree(string source, string target)
	{
		Directory.CreateDirectory(target);

		foreach (var file in Directory.EnumerateFiles(source))
			File.Copy(file, Path.Combine(target, Path.GetFileName(file)));

		foreach (var folder in Directory.EnumerateDirectories(source))
			CopyTree(folder, Path.Combine(target, Path.GetFileName(folder)));
	}
}

// The staged working copy in <device>/instance/.
public sealed record ImageInstance(string Folder, string ArtifactPath, bool LimineEmbedded, int VerifiedFiles, string LimineNote = null);
