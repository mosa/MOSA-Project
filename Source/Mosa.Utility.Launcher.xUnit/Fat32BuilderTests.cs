// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Text;
using Mosa.Compiler.Framework;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public sealed class Fat32BuilderTests
{
	[Fact]
	public void DefaultSettingsUseFat32()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();

		Assert.Equal("fat32", settings.FileSystem);
	}

	[Theory]
	[InlineData("FAT32", "FAT32   ", 82)]
	[InlineData("FAT16", "FAT16   ", 54)]
	public void BuilderAcceptsUppercaseFileSystemsAfterSettingsNormalization(string fileSystem, string expected, int typeOffset)
	{
		var folder = Path.Combine(Path.GetTempPath(), "mosa-fat32-builder-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		var kernel = Path.Combine(folder, "kernel.bin");
		var image = Path.Combine(folder, "boot.img");

		try
		{
			File.WriteAllBytes(kernel, [1, 2, 3]);
			var builder = new Builder(new MosaSettings(), new CompilerHooks());
			builder.MosaSettings.OutputFile = kernel;
			builder.MosaSettings.ImageFirmware = "uefi";
			builder.MosaSettings.ImageFormat = "img";
			builder.MosaSettings.Platform = "x64";
			builder.MosaSettings.FileSystem = fileSystem;
			builder.MosaSettings.DiskBlocks = 0;

			var createImage = typeof(Builder).GetMethod("CreateDiskImage", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(createImage);
			createImage.Invoke(builder, [image]);

			using var stream = File.OpenRead(image);
			stream.Position = 2048L * 512 + typeOffset;
			using var reader = new BinaryReader(stream, Encoding.ASCII);
			Assert.Equal(expected, Encoding.ASCII.GetString(reader.ReadBytes(8)));
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}
}
