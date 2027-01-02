// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

// The end-to-end QEMU run: a 512-byte boot sector that writes
// ##OK## to COM1 and leaves through isa-debug-exit. Skipped on
// machines without qemu-system-x86_64.
public sealed class QemuRunTests : IDisposable
{
	private readonly SocketTestSession session;

	public QemuRunTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	private static readonly byte[] BootSector =
	{
		0xBE, 0x20, 0x7C, 0xAC, 0x84, 0xC0, 0x74, 0x10, 0x50, 0xBA, 0xFD, 0x03,
		0xEC, 0xA8, 0x20, 0x74, 0xFB, 0x58, 0xBA, 0xF8, 0x03, 0xEE, 0xEB, 0xEB,
		0xBA, 0xF4, 0x00, 0xB0, 0x00, 0xEE, 0xEB, 0xFE,
	};

	[QemuFact]
	public async Task QemuRunPassesChecks()
	{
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
			await session.ConnectLabAsync(client, host.BoundPort);

			var reader = new StreamReader(client.GetStream());
			var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			_ = await session.ReadLineAsync(reader);

			async Task<string> Command(string line)
			{
				await session.WriteLineAsync(writer, line);

				while (true)
				{
					var reply = await session.ReadLineAsync(reader);
					Assert.NotNull(reply);

					if (reply.StartsWith("OK") || reply.StartsWith("ERR"))
						return reply;
				}
			}

			Assert.StartsWith("OK device=qemu-t", await Command("register device kind=virtual-qemu name=qemu-t platform=x64 qemu-extra=\"-device isa-debug-exit,iobase=0xf4,iosize=0x04\""));
			Assert.Equal("OK selected=qemu-t", await Command("select qemu-t"));
			Assert.StartsWith("OK device=qemu-t image=BootTest-x64-Raw", await Command($"file image={imagePath} manifest={Path.Combine(Path.GetDirectoryName(imagePath), ImageManifest.FileName)}"));
			Assert.Equal("OK device=qemu-t run=1 started", await Command($"run checks={checksPath} timeout=30"));

			var deadline = DateTimeOffset.Now + TimeSpan.FromSeconds(30);
			string terminal = null;

			while (DateTimeOffset.Now < deadline && terminal == null)
			{
				var line = await session.ReadLineAsync(reader);
				Assert.NotNull(line);

				if (line.Contains("run=1 result="))
					terminal = line;
			}

			Assert.NotNull(terminal);
			Assert.True(terminal.StartsWith("OK device=qemu-t run=1 result=PASS"), terminal);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[QemuFact]
	public async Task OverrideRefusesRunningQemu()
	{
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
			await session.ConnectLabAsync(client, host.BoundPort);
			var reader = new StreamReader(client.GetStream());
			var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			_ = await session.ReadLineAsync(reader);
			var events = new List<string>();

			async Task<string> Command(string line)
			{
				await session.WriteLineAsync(writer, line);

				while (true)
				{
					var reply = await session.ReadLineAsync(reader);
					Assert.NotNull(reply);

					if (reply.StartsWith("* ", StringComparison.Ordinal))
					{
						events.Add(reply);
						continue;
					}

					if (reply.StartsWith("OK") || reply.StartsWith("ERR"))
						return reply;
				}
			}

			const string Registration = "register device name=qemu-t mac=52-54-00-aa-00-42 kind=virtual-qemu platform=x64 -override";
			Assert.EndsWith("registered", await Command(Registration));
			Assert.Equal("OK selected=qemu-t", await Command("select qemu-t"));
			Assert.StartsWith("OK device=qemu-t image=", await Command($"file image={Channel.Quote(imagePath)} manifest={Channel.Quote(Path.Combine(Path.GetDirectoryName(imagePath), ImageManifest.FileName))}"));
			Assert.Equal("OK device=qemu-t power=on", await Command("power on"));
			var device = host.Devices.Find("qemu-t");
			Assert.True(device.Qemu.IsRunning);
			Assert.Equal("on", device.PowerStage);
			Assert.NotNull(device.PowerSince);
			var startingEvent = events.FindIndex(line => line.Contains("power=starting method=qemu", StringComparison.Ordinal));
			var onEvent = events.FindIndex(line => line.Contains("power=on method=qemu", StringComparison.Ordinal));
			Assert.True(startingEvent >= 0 && onEvent > startingEvent, string.Join(Environment.NewLine, events));

			Assert.StartsWith("ERR device-busy", await Command(Registration));
			Assert.True(device.Qemu.IsRunning);
			Assert.Equal("OK device=qemu-t power=off", await Command("power off"));
			Assert.Equal("off", device.PowerStage);
			Assert.Null(device.PowerSince);
			Assert.Contains(events, line => line.Contains("power=stopping method=qemu", StringComparison.Ordinal));
			Assert.Contains(events, line => line.Contains("power=off method=qemu", StringComparison.Ordinal));
			Assert.EndsWith("registered", await Command(Registration));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
