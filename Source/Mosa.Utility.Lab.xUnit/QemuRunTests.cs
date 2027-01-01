// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// The end-to-end QEMU run: a 512-byte boot sector that writes
// ##OK## to COM1 and leaves through isa-debug-exit. Skipped (by
// early return) on machines without qemu-system-x86_64 - MOSA's
// CI images have it, a bare dev box may not.
public class QemuRunTests
{
	private static readonly byte[] BootSector =
	{
		0xBE, 0x20, 0x7C, 0xAC, 0x84, 0xC0, 0x74, 0x10, 0x50, 0xBA, 0xFD, 0x03,
		0xEC, 0xA8, 0x20, 0x74, 0xFB, 0x58, 0xBA, 0xF8, 0x03, 0xEE, 0xEB, 0xEB,
		0xBA, 0xF4, 0x00, 0xB0, 0x00, 0xEE, 0xEB, 0xFE,
	};

	private static bool HasQemu()
	{
		return File.Exists(QemuDevice.FindExecutable(new DeviceConfig { Platform = "x64" }));
	}

	[Fact]
	public async Task QemuRunPassesChecks()
	{
		if (!HasQemu())
			return;

		var root = Path.Combine(Path.GetTempPath(), "MosaLabQemu-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var image = BootSector.Concat(System.Text.Encoding.ASCII.GetBytes("##OK##\r\n\0")).ToArray();
			Array.Resize(ref image, 512);
			image[510] = 0x55;
			image[511] = 0xAA;

			var imagePath = Path.Combine(root, "boot.img");
			File.WriteAllBytes(imagePath, image);
			new ImageManifest("BootTest", "x64", "Raw", "t1", "image", "boot.img", Array.Empty<ImageManifest.FileEntry>())
				.Save(Path.Combine(root, "manifest.txt"));

			var checksPath = Path.Combine(root, "ok.checks");
			File.WriteAllText(checksPath, "1,BootOK,contains \"##OK##\"\n");

			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, true));
			using var client = new TcpClient();
			await client.ConnectAsync("127.0.0.1", host.BoundPort);

			var reader = new StreamReader(client.GetStream());
			var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			_ = await reader.ReadLineAsync();

			async Task<string> Command(string line)
			{
				await writer.WriteLineAsync(line);

				while (true)
				{
					var reply = await reader.ReadLineAsync();
					Assert.NotNull(reply);

					if (reply.StartsWith("OK") || reply.StartsWith("ERR"))
						return reply;
				}
			}

			Assert.StartsWith("OK device=qemu-t", await Command("register device kind=virtual-qemu name=qemu-t platform=x64 qemu-extra=\"-device isa-debug-exit,iobase=0xf4,iosize=0x04\""));
			Assert.Equal("OK selected=qemu-t", await Command("select qemu-t"));
			Assert.StartsWith("OK device=qemu-t image=BootTest-x64-Raw", await Command($"file image={imagePath}"));
			Assert.Equal("OK device=qemu-t run=1 started", await Command($"run checks={checksPath} timeout=30"));

			var deadline = DateTimeOffset.Now + TimeSpan.FromSeconds(30);
			string terminal = null;

			while (DateTimeOffset.Now < deadline && terminal == null)
			{
				var line = await reader.ReadLineAsync();
				Assert.NotNull(line);

				if (line.Contains("run=1 result="))
					terminal = line;
			}

			Assert.NotNull(terminal);
			Assert.StartsWith("OK device=qemu-t run=1 result=PASS", terminal);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public async Task OverrideRefusesRunningQemu()
	{
		if (!HasQemu())
			return;

		var root = Path.Combine(Path.GetTempPath(), "MosaLabOverride-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var image = new byte[512];
			image[0] = 0xEB;
			image[1] = 0xFE;
			image[510] = 0x55;
			image[511] = 0xAA;
			var imagePath = Path.Combine(root, "boot.img");
			File.WriteAllBytes(imagePath, image);
			new ImageManifest("BootTest", "x64", "Raw", "t1", "image", "boot.img", Array.Empty<ImageManifest.FileEntry>())
				.Save(Path.Combine(root, "manifest.txt"));

			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, true));
			using var client = new TcpClient();
			await client.ConnectAsync("127.0.0.1", host.BoundPort);
			var reader = new StreamReader(client.GetStream());
			var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			_ = await reader.ReadLineAsync();

			async Task<string> Command(string line)
			{
				await writer.WriteLineAsync(line);

				while (true)
				{
					var reply = await reader.ReadLineAsync();
					Assert.NotNull(reply);

					if (reply.StartsWith("OK") || reply.StartsWith("ERR"))
						return reply;
				}
			}

			const string Registration = "register device name=qemu-t mac=52-54-00-aa-00-42 kind=virtual-qemu platform=x64 -override";
			Assert.EndsWith("registered", await Command(Registration));
			Assert.Equal("OK selected=qemu-t", await Command("select qemu-t"));
			Assert.StartsWith("OK device=qemu-t image=", await Command($"file image={Channel.Quote(imagePath)}"));
			Assert.Equal("OK device=qemu-t power=on", await Command("power on"));
			Assert.True(host.Devices.Find("qemu-t").Qemu.IsRunning);
			Assert.StartsWith("ERR device-busy", await Command(Registration));
			Assert.True(host.Devices.Find("qemu-t").Qemu.IsRunning);
			Assert.Equal("OK device=qemu-t power=off", await Command("power off"));
			Assert.EndsWith("registered", await Command(Registration));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
