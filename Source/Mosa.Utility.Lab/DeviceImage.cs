// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;
using Mosa.Compiler.Common;
using Mosa.Utility.BootImage;
using Mosa.Utility.Composer;

namespace Mosa.Utility.Lab;

// A device's one current image (spec 13.1): the filed artifact,
// manifest.txt, and - for loose sets - the files/ payload, all in
// <device>/image/. The filed image is never modified in place and
// never booted; the lab boots only the staged instance copy.
public sealed class DeviceImage
{
	// The loose-set kernel's name in a serve root (spec 13.2).
	public const string LooseKernelName = "mosa.bin";

	private DeviceImage(ImageManifest manifest, string artifactName, long size, string packagePath = null, bool isPackageImage = false, IReadOnlyList<string> warnings = null, string generation = null)
	{
		Manifest = manifest;
		ArtifactName = artifactName;
		Size = size;
		ComposerPackagePath = packagePath;
		IsPackageImage = isPackageImage;
		Warnings = warnings ?? Array.Empty<string>();
		Generation = generation;
	}

	public ImageManifest Manifest { get; }

	public string ArtifactName { get; }

	public long Size { get; }

	public string ComposerPackagePath { get; }

	public bool IsComposerPackage => ComposerPackagePath != null;

	public bool IsPackageImage { get; }

	public IReadOnlyList<string> Warnings { get; }

	public string Generation { get; }

	public string Identity => Manifest.Identity;

	internal DeviceImage WithWarnings(IReadOnlyList<string> warnings)
		=> warnings == null || warnings.Count == 0 ? this : new DeviceImage(Manifest, ArtifactName, Size, ComposerPackagePath, IsPackageImage, warnings, Generation);

	public static string ImageFolder(string deviceFolder) => Path.Combine(deviceFolder, "image");

	// The device's filed image, or null when none is filed.
	public static DeviceImage Load(string deviceFolder)
	{
		var folder = ImageFolder(deviceFolder);
		var packagePath = Path.Combine(folder, "package.zip");
		var composerSpecificationPath = Path.Combine(folder, VirtualPackage.PackageSpecificationName);

		if (File.Exists(composerSpecificationPath))
		{
			var specification = VirtualContainer.FromManifestText(File.ReadAllText(composerSpecificationPath));
			var imageName = specification.GetValue("image");
			if (imageName != null)
			{
				var imagePath = ResolveInsideFolder(folder, imageName);
				if (File.Exists(imagePath))
					return LoadComposerImage(folder, specification, imageName);
			}
		}

		if (File.Exists(packagePath))
			return LoadComposerPackage(packagePath);

		var manifestPath = Path.Combine(folder, ImageManifest.FileName);

		if (!File.Exists(manifestPath))
			return null;

		var manifest = ImageManifest.Load(manifestPath);
		var artifactName = ResolveArtifactName(folder, manifest);

		if (artifactName == null)
			throw new LabException("bad-image", $"The filed image in {folder} has no artifact file.");

		return new DeviceImage(manifest, artifactName, new FileInfo(Path.Combine(folder, artifactName)).Length);
	}



	private static string ResolveInsideFolder(string folder, string name)
	{
		if (string.IsNullOrWhiteSpace(name) || Path.IsPathRooted(name))
			throw new LabException("bad-image", $"Composer package contains an invalid image path: {name}");
		var root = Path.GetFullPath(folder);
		var fullPath = Path.GetFullPath(Path.Combine(root, name));
		if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			throw new LabException("bad-image", $"Composer image path escapes its folder: {name}");
		return fullPath;
	}

	private static DeviceImage LoadComposerImage(string folder, VirtualContainer specification, string imageName)
	{
		var kernelName = specification.GetValue("kernel");
		var platform = specification.GetValue("platform") ?? "unknown";
		var imageNameWithoutExtension = Path.GetFileNameWithoutExtension(imageName);
		var name = specification.GetValue("name") ?? imageNameWithoutExtension;
		var manifest = new ImageManifest(name, platform, specification.GetValue("profile") ?? "Default", specification.GetValue("build") ?? string.Empty,
			"image", imageName, Array.Empty<ImageManifest.FileEntry>())
		{
			KernelFile = kernelName,
		};
		return new DeviceImage(manifest, imageName, new FileInfo(ResolveInsideFolder(folder, imageName)).Length, generation: specification.GetValue("generation"));
	}

	private static DeviceImage LoadComposerPackage(string packagePath)
	{
		using var package = new ZipVirtualPackage(packagePath);
		var specification = VirtualContainer.FromManifestText(package.ReadSpecificationText());
		var imageName = specification.GetValue("image");
		var kernelName = specification.GetValue("kernel");
		var platform = specification.GetValue("platform") ?? "unknown";
		var packageName = specification.GetValue("name")
			?? Path.GetFileNameWithoutExtension(kernelName ?? imageName ?? packagePath).Replace(' ', '-');
		var manifest = new ImageManifest(packageName, platform, specification.GetValue("profile") ?? "Default", specification.GetValue("build") ?? string.Empty,
			imageName == null ? "package" : "image", imageName ?? "package.zip", Array.Empty<ImageManifest.FileEntry>())
		{
			KernelFile = kernelName,
		};

		if (imageName != null && package.ResolveFile(imageName) == null)
			throw new LabException("bad-image", $"Image package does not contain its image file '{imageName}'.");

		return new DeviceImage(manifest, imageName ?? "package.zip", new FileInfo(packagePath).Length, packagePath, imageName != null, generation: specification.GetValue("generation"));
	}

	private static string ResolveArtifactName(string imageFolder, ImageManifest manifest)
	{
		if (!string.IsNullOrEmpty(manifest.Artifact) && File.Exists(Path.Combine(imageFolder, manifest.Artifact)))
			return manifest.Artifact;

		var candidates = Directory.EnumerateFiles(imageFolder)
			.Select(Path.GetFileName)
			.Where(name => name != ImageManifest.FileName)
			.ToList();

		return candidates.Count == 1 ? candidates[0] : null;
	}

	// Filing (protocol 4.1): copies the artifact and manifest into
	// the device's image/ folder, replacing any previous image.
	// imagePath is a file (disk image or kernel) or a folder
	// holding the artifact, manifest.txt, and files/ payload.
	// The source is never modified or deleted.
	public static DeviceImage FileInto(string deviceFolder, string imagePath, string manifestPath, string devicePlatform = null, string deviceFirmware = null)
	{
		// The Composer creates the kernel/system package at filing;
		// image creation is deferred until the selected device stages.
		if (StandardImage.IsBareKernel(imagePath, manifestPath))
			return ComposerIntegration.FileKernel(deviceFolder, imagePath);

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
			? Path.Combine(imagePath, ImageManifest.FileName)
			: Path.Combine(Path.GetDirectoryName(Path.GetFullPath(imagePath)), ImageManifest.FileName));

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
		manifest.Save(Path.Combine(staging, ImageManifest.FileName));

		if (sourceIsFolder)
		{
			var payload = Path.Combine(imagePath, "files");

			if (Directory.Exists(payload))
				CopyTree(payload, Path.Combine(staging, "files"));
		}

		LabHome.ReplaceFolder(staging, folder);

		return Load(deviceFolder);
	}

	// The platform ceiling table (spec 13.4): the device's platform= is a
	// capability ceiling, checked at stage time. ARM and RISC-V are exact.
	public bool MatchesPlatform(string devicePlatform) => devicePlatform switch
	{
		"x64" => Manifest.Platform is "x64" or "x86",
		"x86" => Manifest.Platform is "x86",
		"arm64" => Manifest.Platform is "arm64",
		"arm32" => Manifest.Platform is "arm32",
		"riscv64" => Manifest.Platform is "riscv64",
		_ => devicePlatform == Manifest.Platform,
	};

	// Builds the instance copy (spec 13.2): the only thing the lab
	// ever boots. Loose sets lay out the serve root (kernel as
	// mosa.bin and payload at relative paths). Disk-boot staging
	// persists limine.conf in the instance; PXE staging keeps it
	// on the ImageInstance for TFTP to serve from memory.
	public ImageInstance Stage(string deviceFolder, string limineText, bool persistLimineConfig = true)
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
			if (persistLimineConfig)
				File.WriteAllText(Path.Combine(instanceFolder, LimineConfig.FileNameFor(limineText)), limineText);

			return new ImageInstance(instanceFolder, Path.Combine(instanceFolder, LooseKernelName), persistLimineConfig, verified, null, persistLimineConfig ? null : limineText);
		}

		var artifactTarget = Path.Combine(instanceFolder, ArtifactName);

		if (IsPackageImage)
		{
			using var package = new ZipVirtualPackage(ComposerPackagePath);
			var file = package.ResolveFile(ArtifactName)
				?? throw new LabException("bad-image", $"Image package does not contain its image file '{ArtifactName}'.");
			using var source = file.OpenRead();
			using var target = File.Create(artifactTarget);
			source.CopyTo(target);
		}
		else
		{
			File.Copy(Path.Combine(imageFolder, ArtifactName), artifactTarget);
		}

		if (!persistLimineConfig && !Manifest.IsLoose && Manifest.KernelFile != null)
		{
			var kernelName = Manifest.KernelFile;
			var kernelTarget = Path.Combine(instanceFolder, LooseKernelName);
			ComposerIntegration.ExtractKernelFromDisk(artifactTarget, kernelName, kernelTarget);
			File.Delete(artifactTarget);
			return new ImageInstance(instanceFolder, kernelTarget, false, 0, null, limineText);
		}

		if (!persistLimineConfig)
			return new ImageInstance(instanceFolder, artifactTarget, false, 0, null, limineText);

		if (DiskImageLimine.TryEmbed(artifactTarget, limineText, out var note))
			return new ImageInstance(instanceFolder, artifactTarget, true, 0);

		var configName = LimineConfig.FileNameFor(limineText);
		File.WriteAllText(Path.Combine(instanceFolder, configName), limineText);
		return new ImageInstance(instanceFolder, artifactTarget, false, 0, $"{configName} could not be embedded ({note}); it travels beside the image copy.");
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
			catch (LabException)
			{
				// Not a manifest at all - the ordinary path decides.
			}
			catch (IOException)
			{
				// An unreadable candidate cannot define the build path.
			}
		}

		return null;
	}

	// The payload names a build manifest lists, in order
	// (used to assemble an uploaded build).
	public static List<string> BuildPayloadNames(string buildManifestPath)
		=> ImageManifest.Load(buildManifestPath).Files.Select(file => file.Path).ToList();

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
		var manifest = ImageManifest.Load(buildManifestPath);
		var name = manifest.Name;
		var platform = manifest.Platform;
		var profile = manifest.Profile.Length > 0 ? manifest.Profile : "Default";
		var build = manifest.Build;
		var manifestFolder = Path.GetDirectoryName(Path.GetFullPath(buildManifestPath));
		var home = manifest.Home ?? manifestFolder;

		if (!Path.IsPathRooted(home))
			home = Path.GetFullPath(Path.Combine(manifestFolder, home));

		var firmware = manifest.Firmware ?? "bios";
		var fileSystem = manifest.FileSystem ?? "FAT32";
		var volumeLabel = manifest.VolumeLabel ?? "MOSA";
		var blockCount = manifest.BlockCount;

		var artifactName = Sanitize(name) + ".img";
		var identity = new ImageManifest(name, platform, profile, build, "image", artifactName, Array.Empty<ImageManifest.FileEntry>());
		var limine = LimineConfig.Generate(identity, new LimineOptions("0.0.0.0", 0, null, artifactName, null));

		var includes = new List<IncludeFile>();

		foreach (var payloadName in BuildPayloadNames(buildManifestPath))
		{
			var payloadPath = Path.Combine(home, payloadName);

			if (!File.Exists(payloadPath))
				throw new LabException("bad-image", $"Build manifest payload not found: {payloadPath}");

			includes.Add(new IncludeFile(payloadPath));
		}

		includes.Add(new IncludeFile(LimineConfig.FileNameFor(limine), Encoding.UTF8.GetBytes(limine)));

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

		identity.Save(Path.Combine(staging, ImageManifest.FileName));
		File.Copy(buildManifestPath, Path.Combine(staging, ImageManifest.BuildFileName));

		LabHome.ReplaceFolder(staging, folder);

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
		var identity = new ImageManifest(script.Name, script.Platform, script.Profile, script.Build, "image", artifactName, Array.Empty<ImageManifest.FileEntry>()) { KernelFile = "kernel.bin" };

		var limine = LimineConfig.Generate(identity, new LimineOptions("0.0.0.0", 0, null, "kernel.bin", null));
		var injections = new Dictionary<string, byte[]>
		{
			[LimineConfig.FileNameFor(limine)] = Encoding.UTF8.GetBytes(limine),
		};

		switch (script.Boot)
		{
			case BootKind.Mbr:
				injections["limine-bios.sys"] = StandardImage.Resource("Limine.limine-bios.sys");
				break;

			case BootKind.Gpt:
				injections[script.Platform == "arm64" ? "EFI/BOOT/BOOTAA64.EFI" : "EFI/BOOT/BOOTX64.EFI"] =
					StandardImage.Resource(script.Platform == "arm64" ? "Pxe.BOOTAA64.EFI" : "Pxe.BOOTX64.EFI");
				break;
		}

		var folder = ImageFolder(deviceFolder);
		var staging = folder + ".new";

		if (Directory.Exists(staging))
			Directory.Delete(staging, true);

		Directory.CreateDirectory(staging);

		var report = ImageComposer.Compose(script, Path.Combine(staging, artifactName), injections);
		identity.Save(Path.Combine(staging, ImageManifest.FileName));
		File.Copy(scriptPath, Path.Combine(staging, "build.script"));
		File.WriteAllLines(Path.Combine(staging, "build-report.txt"), report);

		LabHome.ReplaceFolder(staging, folder);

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
public sealed record ImageInstance(string Folder, string ArtifactPath, bool LimineEmbedded, int VerifiedFiles, string LimineNote = null, string TftpLimineConfig = null);
