// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// The standard composition (spec 13.3, initial integration): a
// bare mosa.bin with no manifest composes the standard image -
// the kernel under its boot name, the lab's boot files and
// limine.conf injected, the static TEST.TXT alongside.
public class StandardImageTests
{
	[Fact]
	public void BareKernelComposesTheStandardImage()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLabHome-" + Guid.NewGuid().ToString("N"));
		var kernelFolder = Path.Combine(Path.GetTempPath(), "MosaLabKernel-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(kernelFolder);
		var kernel = Path.Combine(kernelFolder, "mosa.bin");
		File.WriteAllBytes(kernel, Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["arch"] = "x64" });
			lab.FileImage("qemu-s", kernel);

			var show = lab.Show("qemu-s");
			Assert.Equal("mosa-x64-Default", show["image"]);

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-s"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "mosa.img")));

			lab.Stage("qemu-s");
			Assert.True(File.Exists(Path.Combine(deviceFolder, "instance", "mosa.img")));
		}
		finally
		{
			Directory.Delete(home, true);
			Directory.Delete(kernelFolder, true);
		}
	}

	[Fact]
	public void OtherBareFilesStillRefuse()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLabHome-" + Guid.NewGuid().ToString("N"));
		var folder = Path.Combine(Path.GetTempPath(), "MosaLabKernel-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		var other = Path.Combine(folder, "other.bin");
		File.WriteAllBytes(other, new byte[16]);

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-s", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["arch"] = "x64" });
			var exception = Assert.Throws<LabException>(() => lab.FileImage("qemu-s", other));
			Assert.Equal("bad-image", exception.Code);
		}
		finally
		{
			Directory.Delete(home, true);
			Directory.Delete(folder, true);
		}
	}
}
