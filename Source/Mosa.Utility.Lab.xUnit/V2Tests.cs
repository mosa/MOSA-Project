// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

// The v2 surface: filing by upload, image retrieval, and
// builder-composed images (spec 13.3/13.5, protocol 4.1/4.2).
// The upload/retrieval tests drive a real LabClient over TCP
// against a lab hosted in-process - the two surfaces meet at
// the wire, which is the point.
public class V2Tests
{
	private readonly ITestOutputHelper output;

	public V2Tests(ITestOutputHelper output) => this.output = output;

	private static string TempFolder(string name)
	{
		var folder = Path.Combine(Path.GetTempPath(), name + "-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return folder;
	}

	private static (string Folder, string Manifest) LooseSet(string folder, string arch = "x64")
	{
		Directory.CreateDirectory(Path.Combine(folder, "files"));
		File.WriteAllBytes(Path.Combine(folder, "kernel.bin"), Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));
		File.WriteAllBytes(Path.Combine(folder, "files", "TEST.TXT"), Encoding.ASCII.GetBytes("This is a test file."));
		var manifest = Path.Combine(folder, "manifest.txt");
		File.WriteAllText(manifest, "name=Nova\nplatform=" + arch + "\nprofile=SMP\nbuild=b7\nform=loose\nartifact=kernel.bin\nfile=TEST.TXT,20\n");
		return (folder, manifest);
	}

	[Fact]
	public async Task UploadThenDownloadRoundTripsALooseSet()
	{
		var home = TempFolder("MosaLabHome");
		var source = LooseSet(TempFolder("MosaLabSource"));
		var retrieved = TempFolder("MosaLabRetrieved");

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			await using var session = new SocketTestSession(output.WriteLine);
			session.Log($"[Test] Lab host listening on port {lab.BoundPort}.");
			using var client = await session.RunBlockingAsync("lab client connect", lab, () => new LabClient("127.0.0.1", lab.BoundPort));
			await session.RunBlockingAsync("device registration", client, () => { client.Register("lap", new Dictionary<string, string>
			{
				["kind"] = "physical",
				["platform"] = "x64",
				["mac"] = "00-11-22-33-44-77",
				["serial"] = "udp",
			}); });

			await session.RunBlockingAsync("image upload", client, () => { client.UploadImage("lap", source.Folder, gzip: true); });

			var identity = await session.RunBlockingAsync("image download", client, () => client.DownloadImage("lap", retrieved));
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
		var buildManifest = Path.Combine(buildHome, "build-manifest.txt");
		File.WriteAllText(buildManifest, "name=Composed\nplatform=x64\nprofile=SMP\nbuild=c1\nform=build\nfirmware=bios\nfileSystem=FAT32\nvolumeLabel=MOSA\nblockCount=69632\nfile=kernel.bin\nfile=TEST.TXT\n");

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-c", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			lab.FileImage("qemu-c", buildManifest);

			var show = lab.Show("qemu-c");
			Assert.Equal("Composed-x64-SMP", show["image"]);

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-c"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "Composed.img")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "build-manifest.txt")));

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
