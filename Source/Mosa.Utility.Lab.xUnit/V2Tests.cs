// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// The v2 surface: filing by upload, image retrieval, and
// builder-composed images (spec 13.3/13.5, protocol 4.1/4.2).
// The upload/retrieval tests drive a real LabClient over TCP
// against a lab hosted in-process - the two surfaces meet at
// the wire, which is the point.
public class V2Tests
{
	static string TempFolder(string name)
	{
		var folder = Path.Combine(Path.GetTempPath(), name + "-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return folder;
	}

	static (string Folder, string Manifest) LooseSet(string folder, string arch = "x64")
	{
		Directory.CreateDirectory(Path.Combine(folder, "files"));
		File.WriteAllBytes(Path.Combine(folder, "kernel.bin"), Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));
		File.WriteAllBytes(Path.Combine(folder, "files", "TEST.TXT"), Encoding.ASCII.GetBytes("This is a test file."));
		var manifest = Path.Combine(folder, "manifest.json");
		File.WriteAllText(manifest, "{\"name\":\"Nova\",\"arch\":\"" + arch + "\",\"profile\":\"SMP\",\"build\":\"b7\",\"form\":\"loose\",\"artifact\":\"kernel.bin\",\"files\":[{\"path\":\"TEST.TXT\",\"size\":20}]}");
		return (folder, manifest);
	}

	[Fact]
	public void UploadThenDownloadRoundTripsALooseSet()
	{
		var home = TempFolder("MosaLabHome");
		var source = LooseSet(TempFolder("MosaLabSource"));
		var retrieved = TempFolder("MosaLabRetrieved");

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			using var client = new LabClient("127.0.0.1", lab.BoundPort);
			client.Register("lap", new Dictionary<string, string>
			{
				["kind"] = "physical",
				["arch"] = "x64",
				["mac"] = "00-11-22-33-44-77",
				["serial"] = "udp",
			});

			client.UploadImage("lap", source.Folder, gzip: true);

			var identity = client.DownloadImage("lap", retrieved);
			Assert.Equal("Nova-x64-SMP", identity);
			Assert.Equal(File.ReadAllBytes(Path.Combine(source.Folder, "kernel.bin")), File.ReadAllBytes(Path.Combine(retrieved, "kernel.bin")));
			Assert.Equal(File.ReadAllBytes(Path.Combine(source.Folder, "files", "TEST.TXT")), File.ReadAllBytes(Path.Combine(retrieved, "files", "TEST.TXT")));
		}
		finally
		{
			Directory.Delete(home, true);
			Directory.Delete(source.Folder, true);
			Directory.Delete(retrieved, true);
		}
	}

	[Fact]
	public void BuildManifestComposesADiskImage()
	{
		var home = TempFolder("MosaLabHome");
		var buildHome = TempFolder("MosaLabBuild");
		File.WriteAllBytes(Path.Combine(buildHome, "kernel.bin"), Encoding.ASCII.GetBytes("KERNELBYTES"));
		File.WriteAllBytes(Path.Combine(buildHome, "TEST.TXT"), Encoding.ASCII.GetBytes("This is a test file."));
		var buildManifest = Path.Combine(buildHome, "build-manifest.json");
		File.WriteAllText(buildManifest, "{\"name\":\"Composed\",\"arch\":\"x64\",\"profile\":\"SMP\",\"build\":\"c1\",\"form\":\"build\",\"image\":{\"firmware\":\"bios\",\"fileSystem\":\"FAT32\",\"volumeLabel\":\"MOSA\",\"blockCount\":69632},\"files\":[{\"path\":\"kernel.bin\"},{\"path\":\"TEST.TXT\"}]}");

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-c", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["arch"] = "x64" });
			lab.FileImage("qemu-c", buildManifest);

			var show = lab.Show("qemu-c");
			Assert.Equal("Composed-x64-SMP", show["image"]);

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-c"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "Composed.img")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "build-manifest.json")));

			// The composed image stages like any filed disk image.
			lab.Stage("qemu-c");
			Assert.True(File.Exists(Path.Combine(deviceFolder, "instance", "Composed.img")));
		}
		finally
		{
			Directory.Delete(home, true);
			Directory.Delete(buildHome, true);
		}
	}
}
