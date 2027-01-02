// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Mosa.DeviceSystem.Disks;
using Mosa.FileSystem.FAT;
using Mosa.Utility.BootImage;
using Mosa.Utility.Composer;
using FrameworkDevice = Mosa.DeviceSystem.Framework.Device;

namespace Mosa.Utility.Lab;

internal static class ComposerIntegration
{
	private const string PackageFileName = "package.zip";

	public static DeviceImage FileInto(string deviceFolder, string imagePath, string manifestPath, string devicePlatform, string deviceFirmware, string suppliedPlatform = null)
	{
		if (manifestPath != null || Directory.Exists(imagePath))
		{
			var manifestImage = DeviceImage.FileInto(deviceFolder, imagePath, manifestPath, devicePlatform, deviceFirmware);
			return WithPlatformWarning(manifestImage, manifestImage.Manifest.Platform, suppliedPlatform);
		}

		if (!File.Exists(imagePath))
			throw new LabException("bad-value", $"Image path does not exist on the lab's filesystem: {imagePath}");

		if (TryReadPackage(imagePath, out var specification))
		{
			StorePackage(deviceFolder, imagePath);
			var image = DeviceImage.Load(deviceFolder)
				?? throw new LabException("bad-image", "The filed package could not be loaded.");
			return WithPlatformWarning(image, GetValue(specification, "platform"), suppliedPlatform);
		}

		if (HasPartitionTable(imagePath))
			return WithPlatformWarning(FileDiskImage(deviceFolder, imagePath), "unknown", suppliedPlatform);

		var adjacentManifest = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(imagePath)), ImageManifest.FileName);
		if (CompositionScript.LooksLikeScript(imagePath) || IsBuildManifest(imagePath) || HasAdjacentManifestFor(imagePath, adjacentManifest))
		{
			var built = DeviceImage.FileInto(deviceFolder, imagePath, null, devicePlatform, deviceFirmware);
			return WithPlatformWarning(built, built.Manifest.Platform, suppliedPlatform);
		}

		return FileKernel(deviceFolder, imagePath, suppliedPlatform);
	}

	public static DeviceImage FileKernel(string deviceFolder, string kernelPath, string suppliedPlatform = null)
	{
		if (!File.Exists(kernelPath))
			throw new LabException("bad-value", $"Kernel path does not exist on the lab's filesystem: {kernelPath}");

		var workspace = WorkFolder(deviceFolder);
		Directory.CreateDirectory(workspace);
		var packagePath = Path.Combine(workspace, "system-package.zip");

		try
		{
			var result = new ComposerRunner().Run(new ComposerRunOptions
			{
				Kernel = kernelPath,
				Platform = suppliedPlatform,
				InputStage = ComposerInputStage.Kernel,
				Output = packagePath,
			});

			if (result.PackageError != null)
			{
				if (TryReadPackage(packagePath, out _))
					StorePackage(deviceFolder, packagePath);
				throw new LabException("bad-image", $"Composer failed to write the kernel package: {result.PackageError.Message}");
			}

			if (!File.Exists(packagePath))
				throw new LabException("bad-image", result.Error?.Message ?? "Composer did not produce a kernel package.");

			if (!result.Success)
			{
				var message = result.Error?.Message ?? "Composer could not create the kernel package.";
				if (TryReadPackage(packagePath, out _))
				{
					if (!PackageContainsFile(packagePath, "error.txt"))
						AddPackageError(packagePath, message);
					StorePackage(deviceFolder, packagePath);
				}
				throw new LabException("bad-image", message);
			}

			if (!TryReadPackage(packagePath, out _))
				throw new LabException("bad-image", "Composer reported success but did not write a valid kernel package.");

			StorePackage(deviceFolder, packagePath);
			var image = DeviceImage.Load(deviceFolder)
				?? throw new LabException("bad-image", "Composer wrote a kernel package, but the filed package could not be loaded.");
			return image.WithWarnings(result.Warnings);
		}
		finally
		{
			if (Directory.Exists(workspace))
				Directory.Delete(workspace, true);
		}
	}

	public static DeviceImage ComposeForStage(string deviceFolder, string devicePlatform, string deviceFirmware, bool requiresOnImageBootloader, string limineConfig = null, string suppliedPlatform = null, string homeFolder = null)
	{
		var folder = DeviceImage.ImageFolder(deviceFolder);
		var packagePath = Path.Combine(folder, PackageFileName);
		if (!File.Exists(packagePath))
		{
			var filedImage = DeviceImage.Load(deviceFolder);
			return WithPlatformWarning(filedImage, filedImage?.Manifest.Platform, suppliedPlatform);
		}

		if (!TryReadPackage(packagePath, out var packageSpecification))
			throw new LabException("bad-image", "The stored package does not contain a valid root package specification.");

		if (PackageContainsFile(packagePath, "error.txt"))
		{
			using var failed = new ZipVirtualPackage(packagePath);
			using var errorStream = failed.ResolveFile("error.txt").OpenRead();
			using var errorReader = new StreamReader(errorStream);
			throw new LabException("bad-image", errorReader.ReadToEnd());
		}

		var packageImageName = GetValue(packageSpecification, "image");
		if (packageImageName != null)
		{
			UnpackImagePackage(deviceFolder, packagePath, packageImageName);
			return WithPlatformWarning(DeviceImage.Load(deviceFolder), GetValue(packageSpecification, "platform"), suppliedPlatform);
		}

		if (limineConfig == null)
		{
			var kernelName = GetValue(packageSpecification, "kernel") ?? "kernel.bin";
			var platform = GetValue(packageSpecification, "platform") ?? "unknown";
			var fallbackManifest = new ImageManifest("MOSA", platform, "Default", string.Empty, "image", "image.img", Array.Empty<ImageManifest.FileEntry>()) { KernelFile = kernelName };
			limineConfig = LimineConfig.Generate(fallbackManifest, new LimineOptions("0.0.0.0", 0, null, kernelName, null));
		}

		var workspace = WorkFolder(deviceFolder);
		Directory.CreateDirectory(workspace);
		var inputPath = Path.Combine(workspace, "input.zip");
		var outputPackage = Path.Combine(workspace, "image-package.zip");
		var outputImage = Path.Combine(workspace, "image.img");
		File.Copy(packagePath, inputPath, true);

		try
		{
			ComposerRunResult result;
			using (var packageStream = File.Create(outputPackage))
			using (var imageStream = File.Create(outputImage))
			{
				using var injection = new LabImageInjection(deviceFirmware, requiresOnImageBootloader, limineConfig, homeFolder);
				result = new ComposerRunner().Run(new ComposerRunOptions
				{
					Kernel = inputPath,
					Platform = suppliedPlatform,
					InputStage = ComposerInputStage.System,
					Image = Path.GetFileName(outputImage),
					ImageOutput = imageStream,
					PackageOutput = packageStream,
					ImageInjection = injection,
				});
				packageStream.Flush();
				imageStream.Flush();
			}

			var composeError = result.PackageError?.Message ?? result.Error?.Message ?? "The Composer could not create an image.";
			if (!result.Success && result.PackageError == null && File.Exists(outputPackage) && TryReadPackage(outputPackage, out _) && !PackageContainsFile(outputPackage, "error.txt"))
				AddPackageError(outputPackage, composeError);

			StoreComposeArtifacts(deviceFolder, packagePath, outputPackage, outputImage, Path.GetFileName(outputImage), result.Success,
				composeError);

			if (!result.Success)
				throw new LabException("bad-image", composeError);

			return (DeviceImage.Load(deviceFolder)
				?? throw new LabException("bad-image", "The composed image could not be loaded.")).WithWarnings(result.Warnings);
		}
		finally
		{
			if (Directory.Exists(workspace))
				Directory.Delete(workspace, true);
		}
	}

	private sealed class LabImageInjection : ContainerHandler, IDisposable
	{
		private readonly string firmware;
		private readonly bool requiresOnImageBootloader;
		private readonly string limineConfig;
		private readonly string homeFolder;
		private ZipVirtualPackage bootloaderPackage;
		private VirtualContainer bootloaderContent;

		public LabImageInjection(string firmware, bool requiresOnImageBootloader, string limineConfig, string homeFolder)
		{
			this.firmware = firmware;
			this.requiresOnImageBootloader = requiresOnImageBootloader;
			this.limineConfig = limineConfig;
			this.homeFolder = homeFolder;
		}

		public override void Apply(VirtualContainer container)
		{
			if (container.GetValue("kernel") == null)
				throw new LabException("bad-image", "The system package does not identify its kernel.");
			var detectedPlatform = container.GetValue("platform")
				?? throw new LabException("bad-image", "The kernel platform could not be determined from its ELF header or package specification.");

			ImportHomeBootloader(container, detectedPlatform);

			if (requiresOnImageBootloader)
			{
				if (bootloaderContent == null && !HasRequiredBootloader(container, detectedPlatform, firmware))
					ImportBuiltInBootloader(container, detectedPlatform, firmware);

				RequireBootloader(container, detectedPlatform, firmware, bootloaderContent ?? container);
			}

			container.Add("platform", detectedPlatform);
			container.RemoveFile("limine.conf");
			container.Add(VirtualFile.FromBytes("limine.conf", Encoding.UTF8.GetBytes(limineConfig)));
			container.Add(new Mosa.Utility.Composer.FileCommand("limine.conf"));
		}

		private void ImportHomeBootloader(VirtualContainer container, string platform)
		{
			if (homeFolder == null)
				return;

			var folder = Path.Combine(homeFolder, "bootloaders");

			if (!Directory.Exists(folder))
				return;

			foreach (var path in Directory.EnumerateFiles(folder).Where(path => Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase)).OrderBy(path => path, StringComparer.Ordinal))
			{
				var package = new ZipVirtualPackage(path);
				var retained = false;

				try
				{
					var specification = VirtualContainer.FromManifestText(package.ReadSpecificationText());
					var packagePlatform = specification.GetValue("platform");

					if (string.IsNullOrWhiteSpace(packagePlatform))
						throw new LabException("bad-image", $"Bootloader package '{path}' does not declare platform= in its specification.");

					if (!packagePlatform.Equals(platform, StringComparison.OrdinalIgnoreCase))
						continue;

					if (bootloaderPackage != null)
						throw new LabException("bad-image", $"More than one home bootloader package declares platform '{platform}'.");

					bootloaderPackage = package;
					retained = true;
				}
				finally
				{
					if (!retained)
						package.Dispose();
				}
			}

			if (bootloaderPackage == null)
				return;

			var source = bootloaderPackage.ReadContainer();
			bootloaderContent = source;

			foreach (var file in source.Files)
			{
				var name = file.Name;

				if (name.Equals(VirtualPackage.PackageSpecificationName, StringComparison.OrdinalIgnoreCase))
				{
					var number = 1;

					while (container.GetFile($"package-specification-{number}.txt") != null)
						number++;

					name = $"package-specification-{number}.txt";
				}

				container.RemoveFile(name);
				container.Add(name == file.Name ? file : VirtualFile.FromStream(name, file.OpenRead).AsMetadata());
			}

			foreach (var pair in source.NameValues.Where(pair => pair.Name.Equals("bootcode", StringComparison.OrdinalIgnoreCase)))
				container.Add(pair.Name, pair.Value, pair.Comment);

			foreach (var command in source.Commands.Where(command => command is Mosa.Utility.Composer.FileCommand or Mosa.Utility.Composer.MkdirCommand or AttribCommand))
				container.Add(command);
		}

		public void Dispose() => bootloaderPackage?.Dispose();

		private static bool HasRequiredBootloader(VirtualContainer source, string platform, string firmware)
		{
			var isUefi = platform.Equals("arm64", StringComparison.OrdinalIgnoreCase)
				|| firmware?.Equals("uefi", StringComparison.OrdinalIgnoreCase) == true;

			if (isUefi)
			{
				var bootFile = platform.Equals("arm64", StringComparison.OrdinalIgnoreCase) ? "BOOTAA64.EFI" : "BOOTX64.EFI";
				return source.Files.Any(file => !file.IsMetadata && Path.GetFileName(file.Name).Equals(bootFile, StringComparison.OrdinalIgnoreCase));
			}

			var bootloader = source.Files.FirstOrDefault(file => !file.IsMetadata && Path.GetFileName(file.Name).Equals("limine-bios.sys", StringComparison.OrdinalIgnoreCase));
			var bootCodeName = source.GetValue("bootcode");
			var bootCode = string.IsNullOrWhiteSpace(bootCodeName) ? null : source.GetFile(bootCodeName);
			return bootloader != null && bootCode != null && !bootCode.IsMetadata;
		}

		private static void ImportBuiltInBootloader(VirtualContainer container, string platform, string firmware)
		{
			var isUefi = platform.Equals("arm64", StringComparison.OrdinalIgnoreCase)
				|| firmware?.Equals("uefi", StringComparison.OrdinalIgnoreCase) == true;
			var resources = new List<(string FileName, string ResourceName)>();

			if (isUefi)
			{
				if (platform.Equals("arm64", StringComparison.OrdinalIgnoreCase))
					resources.Add(("BOOTAA64.EFI", "Pxe.BOOTAA64.EFI"));
				else if (platform.Equals("x64", StringComparison.OrdinalIgnoreCase))
					resources.Add(("BOOTX64.EFI", "Limine.BOOTX64.EFI"));
			}
			else if (platform.Equals("x86", StringComparison.OrdinalIgnoreCase) || platform.Equals("x64", StringComparison.OrdinalIgnoreCase))
			{
				resources.Add(("limine-bios.sys", "Limine.limine-bios.sys"));

				var bootCodeName = container.GetValue("bootcode");
				var bootCode = string.IsNullOrWhiteSpace(bootCodeName) ? null : container.GetFile(bootCodeName);

				if (bootCode == null || bootCode.IsMetadata)
				{
					const string builtInBootCodeName = "limine-bios-hdd.bin";
					if (container.GetFile(builtInBootCodeName) == null)
						container.Add(VirtualFile.FromStream(builtInBootCodeName, () => BootloaderResources.Open("Limine.limine-bios-hdd.bin")));

					container.Add("bootcode", builtInBootCodeName);
				}
			}

			foreach (var (fileName, resourceName) in resources)
			{
				if (container.GetFile(fileName) == null)
					container.Add(VirtualFile.FromStream(fileName, () => BootloaderResources.Open(resourceName)));
			}
		}

		private static void RequireBootloader(VirtualContainer container, string platform, string firmware, VirtualContainer bootloaderSource)
		{
			var isUefi = platform.Equals("arm64", StringComparison.OrdinalIgnoreCase)
				|| firmware?.Equals("uefi", StringComparison.OrdinalIgnoreCase) == true;

			if (isUefi)
			{
				var bootFile = platform.Equals("arm64", StringComparison.OrdinalIgnoreCase) ? "BOOTAA64.EFI" : "BOOTX64.EFI";
				var source = bootloaderSource.Files.FirstOrDefault(file => !file.IsMetadata && Path.GetFileName(file.Name).Equals(bootFile, StringComparison.OrdinalIgnoreCase));

				if (source == null)
					throw new LabException("bad-image", $"The selected bootloader source does not contain the required image bootloader {bootFile}.");

				container.Add(new Mosa.Utility.Composer.FileCommand(source.Name, "EFI\\BOOT\\" + bootFile));
				return;
			}

			var bootloader = bootloaderSource.Files.FirstOrDefault(file => !file.IsMetadata && Path.GetFileName(file.Name).Equals("limine-bios.sys", StringComparison.OrdinalIgnoreCase));
			if (bootloader == null)
				throw new LabException("bad-image", "The selected bootloader source does not contain the required image bootloader limine-bios.sys.");

			if (string.IsNullOrWhiteSpace(bootloaderSource.GetValue("bootcode")))
				throw new LabException("bad-image", "The selected bootloader source does not provide bootcode required for BIOS image boot.");

			container.Add(new Mosa.Utility.Composer.FileCommand(bootloader.Name, "limine-bios.sys"));
		}
	}

	private static bool TryReadPackage(string path, out string specification)
	{
		specification = null;

		try
		{
			using var package = new ZipVirtualPackage(path);
			specification = package.ReadSpecificationText();
			return true;
		}
		catch (InvalidDataException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
		catch (IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static bool PackageContainsFile(string packagePath, string name)
	{
		if (!TryReadPackage(packagePath, out _))
			return false;
		using var package = new ZipVirtualPackage(packagePath);
		return package.ResolveFile(name) != null;
	}

	private static string GetValue(string specification, string key)
		=> VirtualContainer.FromManifestText(specification).GetValue(key);

	private static bool HasAdjacentManifestFor(string imagePath, string manifestPath)
	{
		if (!File.Exists(manifestPath))
			return false;
		try
		{
			var manifest = ImageManifest.Load(manifestPath);
			return manifest.Form == "build" || string.IsNullOrWhiteSpace(manifest.Artifact)
				|| string.Equals(manifest.Artifact, Path.GetFileName(imagePath), StringComparison.OrdinalIgnoreCase);
		}
		catch (LabException)
		{
			return false;
		}
		catch (IOException)
		{
			return false;
		}
	}

	private static bool IsBuildManifest(string path)
	{
		try
		{
			return ImageManifest.Load(path).Form == "build";
		}
		catch (LabException)
		{
			return false;
		}
		catch (IOException)
		{
			return false;
		}
	}

	private static DeviceImage WithPlatformWarning(DeviceImage image, string detectedPlatform, string suppliedPlatform)
	{
		if (image == null || string.IsNullOrWhiteSpace(detectedPlatform) || string.IsNullOrWhiteSpace(suppliedPlatform)
			|| detectedPlatform.Equals(suppliedPlatform, StringComparison.OrdinalIgnoreCase))
			return image;

		return image.WithWarnings([$"The supplied platform '{suppliedPlatform}' does not match the detected platform '{detectedPlatform}'; using '{detectedPlatform}'."]);
	}

	private static string WorkFolder(string deviceFolder) => Path.Combine(deviceFolder, ".composer-work");

	private static void AddPackageError(string packagePath, string message)
	{
		using var stream = File.Open(packagePath, FileMode.Open, FileAccess.ReadWrite);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Update);
		var old = archive.GetEntry("error.txt");
		old?.Delete();
		var error = archive.CreateEntry("error.txt");
		using var writer = new StreamWriter(error.Open(), new UTF8Encoding(false));
		writer.Write(message);
	}

	private static void StorePackage(string deviceFolder, string packagePath)
	{
		var folder = DeviceImage.ImageFolder(deviceFolder);
		var staging = folder + ".new";
		if (Directory.Exists(staging))
			Directory.Delete(staging, true);
		Directory.CreateDirectory(staging);
		File.Copy(packagePath, Path.Combine(staging, PackageFileName), true);
		LabHome.ReplaceFolder(staging, folder);
	}

	private static void StoreComposeArtifacts(string deviceFolder, string sourcePackage, string recordPackage, string imagePath, string imageName, bool success, string errorMessage = null)
	{
		var folder = DeviceImage.ImageFolder(deviceFolder);
		var staging = folder + ".new";
		if (Directory.Exists(staging))
			Directory.Delete(staging, true);
		Directory.CreateDirectory(staging);
		File.Copy(sourcePackage, Path.Combine(staging, PackageFileName), true);

		var imageTarget = success ? ResolveInsideFolder(staging, imageName) : null;
		if (success)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(imageTarget));
			File.Copy(imagePath, imageTarget, true);
		}

		if (File.Exists(recordPackage) && TryReadPackage(recordPackage, out _))
		{
			using var package = new ZipVirtualPackage(recordPackage);
			var recordNames = success
				? ReadPackageEntryNames(recordPackage, package)
				: ReadRecordNames(package);
			foreach (var recordName in recordNames)
			{
				var record = package.ResolveFile(recordName);
				if (record == null)
					continue;
				var target = ResolveInsideFolder(staging, record.Name);
				var savedPackageTarget = Path.GetFullPath(Path.Combine(staging, PackageFileName));
				if (string.Equals(target, savedPackageTarget, StringComparison.OrdinalIgnoreCase)
					|| imageTarget != null && string.Equals(target, imageTarget, StringComparison.OrdinalIgnoreCase))
					continue;
				Directory.CreateDirectory(Path.GetDirectoryName(target));
				using var input = record.OpenRead();
				using var output = File.Create(target);
				input.CopyTo(output);
			}
		}

		if (!success && !File.Exists(Path.Combine(staging, "error.txt")))
			File.WriteAllText(Path.Combine(staging, "error.txt"), errorMessage ?? "The Composer could not create an image.", new UTF8Encoding(false));

		LabHome.ReplaceFolder(staging, folder);
	}


	private static IReadOnlyList<string> ReadPackageEntryNames(string packagePath, ZipVirtualPackage package)
	{
		using var archive = ZipFile.OpenRead(packagePath);
		var specification = archive.GetEntry(package.SpecificationName)
			?? archive.Entries.FirstOrDefault(entry => entry.FullName.IndexOf('/') == entry.FullName.LastIndexOf('/')
				&& string.Equals(Path.GetFileName(entry.FullName), package.SpecificationName, StringComparison.OrdinalIgnoreCase));
		if (specification == null)
			throw new LabException("bad-image", "The Composer package specification could not be located at the package root.");

		var rootPrefix = specification.FullName[..(specification.FullName.LastIndexOf('/') + 1)];
		return archive.Entries
			.Where(entry => entry.FullName.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) && !entry.FullName.EndsWith('/'))
			.Select(entry => entry.FullName[rootPrefix.Length..])
			.ToArray();
	}

	private static bool NamesEqual(string first, string second)
		=> string.Equals(first?.Replace('/', '\\'), second?.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);

	private static IReadOnlyList<string> ReadRecordNames(ZipVirtualPackage package)
	{
		var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { package.SpecificationName };
		var specifications = new Queue<string>();
		specifications.Enqueue(package.SpecificationName);
		for (var number = 1; ; number++)
		{
			var carried = $"package-specification-{number}.txt";
			if (package.ResolveFile(carried) == null)
				break;
			if (names.Add(carried))
				specifications.Enqueue(carried);
		}

		while (specifications.Count > 0)
		{
			var current = specifications.Dequeue();
			var file = package.ResolveFile(current);
			if (file == null)
				continue;
			using var input = file.OpenRead();
			using var reader = new StreamReader(input);
			var manifest = VirtualContainer.FromManifestText(reader.ReadToEnd());
			foreach (var metadata in manifest.Commands.OfType<MetadataCommand>())
			{
				if (!names.Add(metadata.FileName))
					continue;
				if (metadata.FileName.StartsWith("package-specification-", StringComparison.OrdinalIgnoreCase))
					specifications.Enqueue(metadata.FileName);
			}
		}

		if (package.ResolveFile("error.txt") != null)
			names.Add("error.txt");
		return names.ToArray();
	}

	private static string ResolveInsideFolder(string folder, string name)
	{
		if (string.IsNullOrWhiteSpace(name) || Path.IsPathRooted(name))
			throw new LabException("bad-image", $"Image package contains an invalid image path: {name}");
		var root = Path.GetFullPath(folder);
		var fullPath = Path.GetFullPath(Path.Combine(root, name));
		if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			throw new LabException("bad-image", $"Image package path escapes its folder: {name}");
		return fullPath;
	}

	private static void UnpackImagePackage(string deviceFolder, string packagePath, string imageName)
	{
		var workspace = WorkFolder(deviceFolder);
		Directory.CreateDirectory(workspace);
		try
		{
			var imagePath = ResolveInsideFolder(workspace, imageName);
			Directory.CreateDirectory(Path.GetDirectoryName(imagePath));
			using (var package = new ZipVirtualPackage(packagePath))
			{
				var imageFile = package.ResolveFile(imageName)
					?? throw new LabException("bad-image", $"Image package does not contain its image file '{imageName}'.");
				using var source = imageFile.OpenRead();
				using var target = File.Create(imagePath);
				source.CopyTo(target);
			}
			StoreComposeArtifacts(deviceFolder, packagePath, packagePath, imagePath, imageName, true);
		}
		finally
		{
			if (Directory.Exists(workspace))
				Directory.Delete(workspace, true);
		}
	}

	private static bool HasPartitionTable(string path)
	{
		if (new FileInfo(path).Length < 512)
			return false;

		using var stream = File.OpenRead(path);
		var sector = new byte[512];
		stream.ReadExactly(sector);
		if (sector[510] != 0x55 || sector[511] != 0xAA)
			return false;

		if (Encoding.ASCII.GetString(sector, 0, 8) == "EFI PART")
			return true;

		for (var index = 0; index < 4; index++)
		{
			var offset = 446 + index * 16;
			if (sector[offset + 4] != 0 && BinaryPrimitives.ReadUInt32LittleEndian(sector.AsSpan(offset + 12, 4)) > 0)
				return true;
		}

		return false;
	}

	private static DeviceImage FileDiskImage(string deviceFolder, string diskPath)
	{
		var folder = DeviceImage.ImageFolder(deviceFolder);
		var staging = folder + ".new";
		if (Directory.Exists(staging))
			Directory.Delete(staging, true);
		Directory.CreateDirectory(staging);
		var imageName = Path.GetFileName(diskPath);
		File.Copy(diskPath, Path.Combine(staging, imageName), true);
		new ImageManifest(Path.GetFileNameWithoutExtension(imageName), "unknown", "Default", string.Empty, "image", imageName, Array.Empty<ImageManifest.FileEntry>())
			.Save(Path.Combine(staging, ImageManifest.FileName));
		LabHome.ReplaceFolder(staging, folder);
		return DeviceImage.Load(deviceFolder)
			?? throw new LabException("bad-image", "The disk image could not be loaded after filing.");
	}

	private static string ReadDiskType(string path)
	{
		using var stream = File.OpenRead(path);
		var sector = new byte[512];
		stream.ReadExactly(sector);
		return sector[450] == 0xEE ? "gpt" : "mbr";
	}

	public static void ExtractKernelFromDisk(string diskPath, string kernelName, string targetPath)
	{
		using var disk = new BlockFileStreamDriver(diskPath);
		var partition = OpenFirstPartition(disk);
		var fat = new FatFileSystem(partition);
		var location = fat.FindEntry(kernelName)
			?? throw new LabException("bad-image", $"Kernel '{kernelName}' is missing from the first partition.");
		using var source = new FatFileStream(fat, location);
		using var target = File.Create(targetPath);
		source.CopyTo(target);
	}

	public static (string FileName, long Size) CreateReadbackPackage(string deviceFolder, DeviceImage image)
	{
		if (image == null || image.IsComposerPackage && !image.IsPackageImage)
			throw new LabException("unknown-image", "The device does not hold a finished image.");

		var workspace = WorkFolder(deviceFolder);
		var staging = (string)null;
		try
		{
			Directory.CreateDirectory(workspace);
			var diskPath = Path.Combine(workspace, "readback.img");
			var imageName = image.ArtifactName;
			if (image.IsPackageImage)
			{
				using var package = new ZipVirtualPackage(image.ComposerPackagePath);
				var file = package.ResolveFile(image.ArtifactName)
					?? throw new LabException("bad-image", $"Image package does not contain '{image.ArtifactName}'.");
				using var source = file.OpenRead();
				using var target = File.Create(diskPath);
				source.CopyTo(target);
			}
			else
			{
				File.Copy(Path.Combine(DeviceImage.ImageFolder(deviceFolder), image.ArtifactName), diskPath, true);
			}

			var kernelName = ReadKernelName(diskPath);
			var platform = ReadKernelPlatform(diskPath, kernelName)
				?? throw new LabException("bad-image", "The kernel platform could not be determined from the first partition's ELF header.");
			var specification = BuildReadbackSpecification(diskPath, imageName, kernelName, platform);
			var packageFileName = Path.GetFileNameWithoutExtension(imageName) + ".zip";
			var packagePath = Path.Combine(deviceFolder, packageFileName);
			staging = packagePath + ".new";
			WriteImagePackage(staging, diskPath, imageName, specification);
			File.Move(staging, packagePath, true);
			return (packageFileName, new FileInfo(packagePath).Length);
		}
		finally
		{
			if (Directory.Exists(workspace))
				Directory.Delete(workspace, true);
			if (staging != null && File.Exists(staging))
				File.Delete(staging);
		}
	}

	private static string BuildReadbackSpecification(string diskPath, string imageName, string kernelName, string platform)
	{
		var lines = new List<string>
		{
			$"image={imageName}",
			$"kernel={kernelName}",
			$"platform={platform}",
			$"disktype={ReadDiskType(diskPath)}",
			$"disksize={new FileInfo(diskPath).Length}",
		};
		var partitions = ReadPartitionEntries(diskPath);
		for (var index = 0; index < partitions.Count; index++)
		{
			var partition = partitions[index];
			lines.Add($"partition-name-{index}={partition.Name}");
			lines.Add($"partition-size-{index}={(long)partition.Sectors * 512}");
			lines.Add($"partition-offset-{index}={(long)partition.Start * 512}");
			lines.Add($"partition-type-{index}={partition.Type}");
			lines.Add($"partition-bootable-{index}={(partition.Bootable ? "true" : "false")}");
		}
		return string.Join("\n", lines) + "\n";
	}

	private static List<(string Name, uint Start, uint Sectors, string Type, bool Bootable)> ReadPartitionEntries(string path)
	{
		using var stream = File.OpenRead(path);
		var sector = new byte[512];
		stream.ReadExactly(sector);
		var result = new List<(string, uint, uint, string, bool)>();
		var isGpt = sector[450] == 0xEE;
		if (isGpt)
		{
			stream.Position = 512;
			var header = new byte[512];
			stream.ReadExactly(header);
			var entriesLba = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(72, 8));
			var entryCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(80, 4));
			var entrySize = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(84, 4));
			var entries = new byte[checked((int)Math.Min(entryCount, 128) * (int)entrySize)];
			stream.Position = checked((long)entriesLba * 512);
			stream.ReadExactly(entries);
			for (var index = 0; index < Math.Min(entryCount, 128); index++)
			{
				var offset = checked((int)index * (int)entrySize);
				if (entries.AsSpan(offset, 16).IndexOfAnyExcept((byte)0) < 0)
					continue;
				var start = BinaryPrimitives.ReadUInt64LittleEndian(entries.AsSpan(offset + 32, 8));
				var end = BinaryPrimitives.ReadUInt64LittleEndian(entries.AsSpan(offset + 40, 8));
				var name = Encoding.Unicode.GetString(entries, offset + 56, Math.Min(72, (int)entrySize - 56)).TrimEnd('\0');
				var type = new Guid(entries.AsSpan(offset, 16)).ToString();
				result.Add((string.IsNullOrEmpty(name) ? $"partition{result.Count}" : name, checked((uint)start), checked((uint)(end - start + 1)), type, false));
			}
		}
		else
		{
			for (var index = 0; index < 4; index++)
			{
				var offset = 446 + index * 16;
				var type = sector[offset + 4];
				var start = BinaryPrimitives.ReadUInt32LittleEndian(sector.AsSpan(offset + 8, 4));
				var count = BinaryPrimitives.ReadUInt32LittleEndian(sector.AsSpan(offset + 12, 4));
				if (type != 0 && count > 0)
					result.Add(($"partition{index}", start, count, $"0x{type:x2}", sector[offset] == 0x80));
			}
		}
		if (result.Count == 0)
			throw new LabException("bad-image", "The disk image's partition table contains no partitions.");
		return result;
	}

	private static void WriteImagePackage(string packagePath, string diskPath, string imageName, string specification)
	{
		using var stream = File.Create(packagePath);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
		var manifest = archive.CreateEntry(VirtualPackage.PackageSpecificationName);
		using (var writer = new StreamWriter(manifest.Open(), new UTF8Encoding(false)))
			writer.Write(specification);
		var image = archive.CreateEntry(imageName, CompressionLevel.NoCompression);
		using var source = File.OpenRead(diskPath);
		using var destination = image.Open();
		source.CopyTo(destination);
	}

	private static string ReadKernelName(string path)
	{
		using var disk = new BlockFileStreamDriver(path);
		var partition = OpenFirstPartition(disk);
		var fat = new FatFileSystem(partition);
		var header = new byte[20];
		for (var skip = 0; ; skip += 256)
		{
			var entries = fat.ReadDirectory(0, skip, 256, out var more);
			foreach (var entry in entries)
			{
				if (entry.IsDirectory)
					continue;
				using var file = new FatFileStream(fat, fat.FindEntry(entry.Name));
				var read = file.Read(header);
				if (read >= 20 && header.AsSpan(0, 4).SequenceEqual(new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F' }))
					return entry.Name;
			}
			if (!more)
				break;
		}
		throw new LabException("bad-image", "The first partition's root contains no ELF kernel.");
	}

	private static string ReadKernelPlatform(string path, string kernelName)
	{
		using var disk = new BlockFileStreamDriver(path);
		var partition = OpenFirstPartition(disk);
		var fat = new FatFileSystem(partition);
		var location = fat.FindEntry(kernelName);
		if (location == null || !location.IsValid)
			return null;
		using var file = new FatFileStream(fat, location);
		Span<byte> header = stackalloc byte[20];
		if (file.Read(header) < 20 || header[4] is not (1 or 2) || header[5] is not (1 or 2))
			return null;
		var machine = header[5] == 1
			? BinaryPrimitives.ReadUInt16LittleEndian(header[18..])
			: BinaryPrimitives.ReadUInt16BigEndian(header[18..]);
		return machine switch { 3 => "x86", 62 => "x64", 40 => "arm32", 183 => "arm64", 243 => "riscv64", _ => null };
	}

	private static PartitionDeviceDriver OpenFirstPartition(BlockFileStreamDriver disk)
	{
		var diskDevice = new FrameworkDevice { DeviceDriver = disk };
		disk.Setup(diskDevice);
		disk.Initialize();
		disk.Start();
		var mbr = new MasterBootBlock(disk);
		var first = mbr.Partitions[0];
		uint start;
		uint blocks;
		if (first.PartitionType == PartitionType.GPT)
		{
			var header = new byte[512];
			disk.ReadBlock(1, 1, header);
			var entriesLba = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(72, 8));
			disk.ReadBlock(checked((uint)entriesLba), 1, header);
			var firstLba = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(32, 8));
			var lastLba = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(40, 8));
			start = checked((uint)firstLba);
			blocks = checked((uint)(lastLba - firstLba + 1));
		}
		else
		{
			start = checked((uint)first.StartLBA);
			blocks = checked((uint)first.TotalBlocks);
		}
		var partition = new PartitionDeviceDriver();
		var configuration = new DiskPartitionConfiguration { Index = 0, ReadOnly = true, StartLBA = start, TotalBlocks = blocks };
		var device = new FrameworkDevice { Configuration = configuration, DeviceDriver = partition, Parent = diskDevice };
		partition.Setup(device);
		partition.Initialize();
		partition.Start();
		return partition;
	}
}
