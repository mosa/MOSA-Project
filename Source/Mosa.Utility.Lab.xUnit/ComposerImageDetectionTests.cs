// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using Mosa.Utility.Composer;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ComposerImageDetectionTests
{
	[Fact]
	public void LooseDiskWithPartitionTableIsFiledAsImagePackage()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabLooseDisk-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		var kernel = Path.Combine(root, "kernel.bin");
		var diskPath = Path.Combine(root, "opaque-extension.data");
		File.WriteAllBytes(kernel, ComposerIntegrationTestsKernel());

		try
		{
			using (var imageStream = File.Create(diskPath))
			{
				var result = new ComposerRunner().Run(new ComposerRunOptions
				{
					Kernel = kernel,
					Image = "source.img",
					ImageOutput = imageStream,
				});
				Assert.True(result.Success, result.Error?.ToString());
			}

			var deviceFolder = Path.Combine(root, "device");
			Directory.CreateDirectory(deviceFolder);
			var image = ComposerIntegration.FileInto(deviceFolder, diskPath, null, "x64", null);
			Assert.False(image.IsComposerPackage);
			Assert.False(image.IsPackageImage);
			Assert.Equal("unknown", image.Manifest.Platform);
			Assert.Equal("opaque-extension.data", image.ArtifactName);
			Assert.Equal(File.ReadAllBytes(diskPath), File.ReadAllBytes(Path.Combine(deviceFolder, "image", image.ArtifactName)));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "package.zip")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void FilingAnotherPackageReplacesTheWholePreviousPackage()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabReplacePackage-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		var deviceFolder = Path.Combine(root, "device");
		Directory.CreateDirectory(deviceFolder);
		var first = CreatePackage(Path.Combine(root, "first.zip"), "first-only.txt");
		var second = CreatePackage(Path.Combine(root, "second.zip"), "second-only.txt");

		try
		{
			ComposerIntegration.FileInto(deviceFolder, first, null, "x64", null);
			ComposerIntegration.FileInto(deviceFolder, second, null, "x64", null);
			using var filed = new ZipVirtualPackage(Path.Combine(deviceFolder, "image", "package.zip"));
			Assert.NotNull(filed.ResolveFile("second-only.txt"));
			Assert.Null(filed.ResolveFile("first-only.txt"));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	private static byte[] ComposerIntegrationTestsKernel()
	{
		var bytes = new byte[2048];
		bytes[0] = 0x7f;
		bytes[1] = (byte)'E';
		bytes[2] = (byte)'L';
		bytes[3] = (byte)'F';
		bytes[4] = 2;
		bytes[5] = 1;
		bytes[18] = 62;
		return bytes;
	}

	private static string CreatePackage(string path, string contentName)
	{
		using var stream = File.Create(path);
		using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
		var spec = archive.CreateEntry("package-specification.txt");
		using (var writer = new StreamWriter(spec.Open()))
			writer.Write($"kernel=kernel.bin\nplatform=x64\nfile {contentName}\n");
		var kernel = archive.CreateEntry("kernel.bin");
		using (var output = kernel.Open())
			output.Write(ComposerIntegrationTestsKernel());
		var content = archive.CreateEntry(contentName);
		using (var output = content.Open())
			output.WriteByte(42);
		return path;
	}

	[Fact]
	public void PartitionedDiskFilingDoesNotReadKernelOrCreateSyntheticPackage()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabPartitionedDisk-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		var diskPath = Path.Combine(root, "partitioned.bin");
		var disk = new byte[4096];
		disk[446 + 4] = 0x83;
		disk[446 + 8] = 1;
		disk[446 + 12] = 7;
		disk[510] = 0x55;
		disk[511] = 0xAA;
		File.WriteAllBytes(diskPath, disk);

		try
		{
			var deviceFolder = Path.Combine(root, "device");
			Directory.CreateDirectory(deviceFolder);
			var image = ComposerIntegration.FileInto(deviceFolder, diskPath, null, "x64", null);
			Assert.Equal("unknown", image.Manifest.Platform);
			Assert.False(image.IsComposerPackage);
			Assert.Equal(disk, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "partitioned.bin")));
			Assert.False(File.Exists(Path.Combine(deviceFolder, "image", "package.zip")));
			var staged = image.Stage(deviceFolder, "config");
			Assert.Equal(disk, File.ReadAllBytes(Path.Combine(staged.Folder, "partitioned.bin")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void WrappedRootImagePackageUnpacksImageAndMetadataWithoutReplacingStoredPackage()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabWrappedImagePackage-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		var deviceFolder = Path.Combine(root, "device");
		Directory.CreateDirectory(deviceFolder);
		var path = Path.Combine(root, "wrapped.zip");
		var imageBytes = Enumerable.Range(0, 2048).Select(value => (byte)(value % 251)).ToArray();
		using (var stream = File.Create(path))
		using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
		{
			var specification = archive.CreateEntry("root/package-specification.txt");
			using (var writer = new StreamWriter(specification.Open()))
				writer.Write("image=image.img\nplatform=x64\nmetadata package-specification-1.txt\nmetadata record.bin\n");
			var carried = archive.CreateEntry("root/package-specification-1.txt");
			using (var writer = new StreamWriter(carried.Open()))
				writer.Write("name=source-build\n");
			var image = archive.CreateEntry("root/image.img", CompressionLevel.NoCompression);
			using (var output = image.Open())
				output.Write(imageBytes);
			var record = archive.CreateEntry("root/record.bin");
			using (var output = record.Open())
				output.WriteByte(42);
			var extraSpecification = archive.CreateEntry("root/source-image-layout.custom");
			using (var writer = new StreamWriter(extraSpecification.Open()))
				writer.Write("source-only-layout=true\n");
			var extraMetadata = archive.CreateEntry("root/records/original-metadata.json");
			using (var writer = new StreamWriter(extraMetadata.Open()))
				writer.Write("{\"source\":\"unreferenced\"}\n");
			var payload = archive.CreateEntry("root/payload/extra.bin");
			using (var output = payload.Open())
				output.Write(new byte[] { 10, 20, 30 });
			var packageNameCollision = archive.CreateEntry("root/package.zip");
			using (var output = packageNameCollision.Open())
				output.Write(new byte[] { 99, 98, 97 });
		}

		try
		{
			ComposerIntegration.FileInto(deviceFolder, path, null, "x64", "bios");
			var savedPackage = File.ReadAllBytes(Path.Combine(deviceFolder, "image", "package.zip"));
			var stagedImage = ComposerIntegration.ComposeForStage(deviceFolder, "x64", "bios", false);
			Assert.Equal(imageBytes, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "image.img")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification.txt")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "package-specification-1.txt")));
			Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "record.bin")));
			Assert.Equal("source-build", File.ReadAllText(Path.Combine(deviceFolder, "image", "package-specification-1.txt")).Split('=')[1].Trim());
			Assert.Equal("source-only-layout=true", File.ReadAllText(Path.Combine(deviceFolder, "image", "source-image-layout.custom")).Trim());
			Assert.Equal("{\"source\":\"unreferenced\"}", File.ReadAllText(Path.Combine(deviceFolder, "image", "records", "original-metadata.json")).Trim());
			Assert.Equal(new byte[] { 10, 20, 30 }, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "payload", "extra.bin")));
			Assert.Equal(savedPackage, File.ReadAllBytes(Path.Combine(deviceFolder, "image", "package.zip")));
			Assert.Equal(imageBytes, File.ReadAllBytes(Path.Combine(stagedImage.Stage(deviceFolder, "config").Folder, "image.img")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

}
