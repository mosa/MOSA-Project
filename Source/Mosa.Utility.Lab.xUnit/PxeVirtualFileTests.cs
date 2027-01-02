// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class PxeVirtualFileTests
{
	[SupportedLabTftpFact]
	public async Task BiosProgramIsServedFromEmbeddedResourceThroughDevicePath()
	{
		var home = Path.Combine(Path.GetTempPath(), "mosa-pxe-virtual-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(home);

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var device = host.Devices.Register(new DeviceConfig { Name = "physical", Mac = "18-03-73-4b-8e-1f", Kind = "physical", Platform = "x64" });
			var mac = MacAddress.ParseBytes(device.Mac);
			var bootPath = $"{Path.GetFileName(device.Folder)}/instance/limine-bios-pxe.bin";

			Assert.Null(host.Pxe.BootFileFor(mac, false));
			Assert.Null(host.Pxe.OpenVirtualFile(bootPath));
			Directory.CreateDirectory(device.InstanceFolder);
			device.LastInstance = new ImageInstance(device.InstanceFolder, "kernel", false, 0, TftpLimineConfig: "first configuration");
			var other = host.Devices.Register(new DeviceConfig { Name = "second", Mac = "18-03-73-4b-8e-20", Kind = "physical", Platform = "x64" });
			Directory.CreateDirectory(other.InstanceFolder);
			other.LastInstance = new ImageInstance(other.InstanceFolder, "kernel", false, 0, TftpLimineConfig: "second configuration");
			Assert.Equal(bootPath, host.Pxe.BootFileFor(mac, false));
			Assert.False(File.Exists(Path.Combine(device.InstanceFolder, "BOOTX64.EFI")));
			Assert.Null(host.Pxe.OpenVirtualFile("other/instance/limine-bios-pxe.bin"));
			Assert.Null(host.Pxe.OpenVirtualFile($"{Path.GetFileName(device.Folder)}/instance/../limine-bios-pxe.bin"));
			Assert.False(File.Exists(Path.Combine(device.InstanceFolder, "limine-bios-pxe.bin")));

			using var embedded = host.Pxe.OpenVirtualFile(bootPath);
			using var expected = new MemoryStream();
			embedded.CopyTo(expected);
			Assert.Equal(25991, expected.Length);
			Assert.Equal("33F630E288FCA9CE1BC341CA904F3D2986F89A2E9937F908F0E39FA0AD257953", Convert.ToHexString(SHA256.HashData(expected.ToArray())));

			using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
			var port = ((IPEndPoint)probe.Client.LocalEndPoint).Port;
			probe.Dispose();
			using var cancellation = new CancellationTokenSource();
			var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var server = TftpServer.RunAsync(IPAddress.Loopback, port, home, message =>
			{
				if (message.StartsWith("[TFTP] Listening on ", StringComparison.Ordinal))
					ready.TrySetResult();
			}, cancellation.Token, openVirtualFile: host.Pxe.OpenVirtualFile);

			try
			{
				var startup = await Task.WhenAny(ready.Task, server).WaitAsync(TimeSpan.FromSeconds(5));

				if (startup != ready.Task)
					await server;

				await ready.Task;
				using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
				var request = Encoding.ASCII.GetBytes($"\0\u0001{bootPath}\0octet\0tsize\0{0}\0");
				await client.SendAsync(request, new IPEndPoint(IPAddress.Loopback, port));
				var options = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(Encoding.ASCII.GetBytes($"\0\u0006tsize\0{expected.Length}\0"), options.Buffer);
				await client.SendAsync(new byte[] { 0, 4, 0, 0 }, options.RemoteEndPoint);
				using var received = new MemoryStream();
				ushort block = 1;

				while (true)
				{
					var packet = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new byte[] { 0, 3, (byte)(block >> 8), (byte)block }, packet.Buffer[..4]);
					await received.WriteAsync(packet.Buffer.AsMemory(4));
					await client.SendAsync(new byte[] { 0, 4, (byte)(block >> 8), (byte)block }, packet.RemoteEndPoint);

					if (packet.Buffer.Length < 516)
						break;

					block++;
				}

				Assert.Equal(expected.ToArray(), received.ToArray());
				Assert.False(File.Exists(Path.Combine(device.InstanceFolder, "limine-bios-pxe.bin")));

				foreach (var staged in new[] { device, other })
				{
					var configPath = $"{Path.GetFileName(staged.Folder)}/instance/limine.conf";
					Assert.False(File.Exists(Path.Combine(staged.InstanceFolder, "limine.conf")));
					request = Encoding.ASCII.GetBytes($"\0\u0001{configPath}\0octet\0");
					await client.SendAsync(request, new IPEndPoint(IPAddress.Loopback, port));
					var configPacket = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new byte[] { 0, 3, 0, 1 }, configPacket.Buffer[..4]);
					Assert.Equal(staged.LastInstance.TftpLimineConfig, Encoding.UTF8.GetString(configPacket.Buffer[4..]));
					await client.SendAsync(new byte[] { 0, 4, 0, 1 }, configPacket.RemoteEndPoint);
				}

				var diskContent = Encoding.ASCII.GetBytes("kernel data");
				File.WriteAllBytes(Path.Combine(device.InstanceFolder, "mosa.bin"), diskContent);
				var kernelPath = $"{Path.GetFileName(device.Folder)}/instance/mosa.bin";
				request = Encoding.ASCII.GetBytes($"\0\u0001{kernelPath}\0octet\0");
				await client.SendAsync(request, new IPEndPoint(IPAddress.Loopback, port));
				var diskPacket = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(new byte[] { 0, 3, 0, 1 }, diskPacket.Buffer[..4]);
				Assert.Equal(diskContent, diskPacket.Buffer[4..]);
				await client.SendAsync(new byte[] { 0, 4, 0, 1 }, diskPacket.RemoteEndPoint);
			}
			finally
			{
				cancellation.Cancel();
				await server.WaitAsync(TimeSpan.FromSeconds(5));
			}
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[SupportedLabTftpFact]
	public async Task UefiDhcpAndTftpServeEmbeddedProgramsWithoutFiles()
	{
		var home = Path.Combine(Path.GetTempPath(), "mosa-pxe-uefi-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(home);

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var x64 = host.Devices.Register(new DeviceConfig { Name = "x64", Mac = "18-03-73-4b-8e-1f", Kind = "physical", Platform = "x64" });
			var arm64 = host.Devices.Register(new DeviceConfig { Name = "arm64", Mac = "18-03-73-4b-8e-20", Kind = "physical", Platform = "arm64" });
			var mac = MacAddress.ParseBytes(x64.Mac);
			var x64Path = $"{Path.GetFileName(x64.Folder)}/instance/BOOTX64.EFI";
			var arm64Path = $"{Path.GetFileName(arm64.Folder)}/instance/BOOTAA64.EFI";
			var pxeFolder = Path.Combine(home, "pxe");
			Directory.CreateDirectory(pxeFolder);
			File.WriteAllText(Path.Combine(pxeFolder, "other-material.txt"), "preserve me");

			Assert.Null(host.Pxe.BootFileFor(mac, true));
			Assert.Null(host.Pxe.OpenVirtualFile(x64Path));

			foreach (var device in new[] { x64, arm64 })
			{
				Directory.CreateDirectory(device.InstanceFolder);
				device.LastInstance = new ImageInstance(device.InstanceFolder, "kernel", false, 0);
			}

			Assert.Null(host.Pxe.OpenVirtualFile($"{Path.GetFileName(arm64.Folder)}/instance/BOOTX64.EFI"));
			Assert.Null(host.Pxe.OpenVirtualFile($"{Path.GetFileName(x64.Folder)}/instance/BOOTAA64.EFI"));
			Assert.Null(host.Pxe.OpenVirtualFile($"{Path.GetFileName(x64.Folder)}/instance/../BOOTX64.EFI"));
			Assert.Equal(arm64Path, host.Pxe.BootFileFor(MacAddress.ParseBytes(arm64.Mac), true));

			using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
			var port = ((IPEndPoint)probe.Client.LocalEndPoint).Port;
			probe.Dispose();
			using var cancellation = new CancellationTokenSource();
			var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var server = TftpServer.RunAsync(IPAddress.Loopback, port, home, message =>
			{
				if (message.StartsWith("[TFTP] Listening on ", StringComparison.Ordinal))
					ready.TrySetResult();
			}, cancellation.Token, openVirtualFile: host.Pxe.OpenVirtualFile);

			try
			{
				var startup = await Task.WhenAny(ready.Task, server).WaitAsync(TimeSpan.FromSeconds(5));

				if (startup != ready.Task)
					await server;

				await ready.Task;
				using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));

				async Task AssertTransfer(string path, string name)
				{
					using var expected = typeof(PxeService).Assembly.GetManifestResourceStream("Pxe." + name);
					Assert.NotNull(expected);
					using var expectedBytes = new MemoryStream();
					await expected.CopyToAsync(expectedBytes);
					var request = Encoding.ASCII.GetBytes($"\0\u0001{path}\0octet\0blksize\0" + "8192\0tsize\0" + "0\0");
					await client.SendAsync(request, new IPEndPoint(IPAddress.Loopback, port));
					var options = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(Encoding.ASCII.GetBytes($"\0\u0006blksize\0" + $"8192\0tsize\0{expectedBytes.Length}\0"), options.Buffer);
					await client.SendAsync(new byte[] { 0, 4, 0, 0 }, options.RemoteEndPoint);
					using var received = new MemoryStream();
					ushort block = 1;

					while (true)
					{
						var packet = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
						Assert.Equal(new byte[] { 0, 3, (byte)(block >> 8), (byte)block }, packet.Buffer[..4]);
						await received.WriteAsync(packet.Buffer.AsMemory(4));
						await client.SendAsync(new byte[] { 0, 4, (byte)(block >> 8), (byte)block }, packet.RemoteEndPoint);

						if (packet.Buffer.Length < 8196)
							break;

						block++;
					}

					Assert.Equal(expectedBytes.ToArray(), received.ToArray());
				}

				foreach (var architecture in new[] { 7, 9 })
				{
					var response = ProxyDhcpServer.BuildResponse(PxeTests.Discover(mac, architecture), IPAddress.Loopback, IPAddress.Loopback, mac,
						(uefi, _) => host.Pxe.BootFileFor(mac, uefi), 67, out _);
					Assert.NotNull(response);
					Assert.Equal(x64Path, PxeTests.BootFileOf(response));
					await AssertTransfer(PxeTests.BootFileOf(response), "BOOTX64.EFI");
				}

				await AssertTransfer(arm64Path, "BOOTAA64.EFI");
				Assert.False(File.Exists(Path.Combine(pxeFolder, "BOOTX64.EFI")));
				Assert.False(File.Exists(Path.Combine(pxeFolder, "BOOTAA64.EFI")));
				Assert.False(File.Exists(Path.Combine(x64.InstanceFolder, "BOOTX64.EFI")));
				Assert.False(File.Exists(Path.Combine(arm64.InstanceFolder, "BOOTAA64.EFI")));
				Assert.Equal("preserve me", File.ReadAllText(Path.Combine(pxeFolder, "other-material.txt")));

				var legacyHomeProgram = Path.Combine(pxeFolder, "BOOTX64.EFI");
				var legacyInstanceProgram = Path.Combine(x64.InstanceFolder, "BOOTX64.EFI");
				File.WriteAllText(legacyHomeProgram, "legacy home file");
				File.WriteAllText(legacyInstanceProgram, "legacy instance file");
				await AssertTransfer(x64Path, "BOOTX64.EFI");
				Assert.Equal("legacy home file", File.ReadAllText(legacyHomeProgram));
				Assert.Equal("legacy instance file", File.ReadAllText(legacyInstanceProgram));
			}
			finally
			{
				cancellation.Cancel();
				await server.WaitAsync(TimeSpan.FromSeconds(5));
			}
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[SupportedLabTftpFact]
	public async Task BiosStageIsServedFromEmbeddedResourceAtLimineSearchPaths()
	{
		var home = Path.Combine(Path.GetTempPath(), "mosa-pxe-stage-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(home);

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var paths = new[] { "limine-bios.sys", "boot/limine-bios.sys", "limine/limine-bios.sys", "boot/limine/limine-bios.sys" };

			foreach (var path in paths)
			{
				using var stage = host.Pxe.OpenVirtualFile(path);
				Assert.NotNull(stage);
				Assert.Equal(355740, stage.Length);
				Assert.Equal("B1BBA82BCB9088EA9D0B6089598AAA0C5FFF0F26B0820B9BABEB50146B408E55", Convert.ToHexString(SHA256.HashData(stage)));
				Assert.False(File.Exists(Path.Combine(home, path.Replace('/', Path.DirectorySeparatorChar))));
			}

			Assert.Null(host.Pxe.OpenVirtualFile("other/limine-bios.sys"));
			Assert.Null(host.Pxe.OpenVirtualFile("../limine-bios.sys"));
			using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
			var port = ((IPEndPoint)probe.Client.LocalEndPoint).Port;
			probe.Dispose();
			using var cancellation = new CancellationTokenSource();
			var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var server = TftpServer.RunAsync(IPAddress.Loopback, port, home, message =>
			{
				if (message.StartsWith("[TFTP] Listening on ", StringComparison.Ordinal))
					ready.TrySetResult();
			}, cancellation.Token, openVirtualFile: host.Pxe.OpenVirtualFile);

			try
			{
				var startup = await Task.WhenAny(ready.Task, server).WaitAsync(TimeSpan.FromSeconds(5));

				if (startup != ready.Task)
					await server;

				await ready.Task;
				using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
				var request = Encoding.ASCII.GetBytes("\0\u0001limine-bios.sys\0octet\0blksize\0" + "8192\0tsize\0" + "0\0");
				await client.SendAsync(request, new IPEndPoint(IPAddress.Loopback, port));
				var options = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
				Assert.Equal(Encoding.ASCII.GetBytes("\0\u0006blksize\0" + "8192\0tsize\0" + "355740\0"), options.Buffer);
				await client.SendAsync(new byte[] { 0, 4, 0, 0 }, options.RemoteEndPoint);
				using var received = new MemoryStream();
				ushort block = 1;

				while (true)
				{
					var packet = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
					Assert.Equal(new byte[] { 0, 3, (byte)(block >> 8), (byte)block }, packet.Buffer[..4]);
					await received.WriteAsync(packet.Buffer.AsMemory(4));
					await client.SendAsync(new byte[] { 0, 4, (byte)(block >> 8), (byte)block }, packet.RemoteEndPoint);

					if (packet.Buffer.Length < 8196)
						break;

					block++;
				}

				Assert.Equal(355740, received.Length);
				Assert.Equal("B1BBA82BCB9088EA9D0B6089598AAA0C5FFF0F26B0820B9BABEB50146B408E55", Convert.ToHexString(SHA256.HashData(received.ToArray())));
				Assert.False(File.Exists(Path.Combine(home, "limine-bios.sys")));
			}
			finally
			{
				cancellation.Cancel();
				await server.WaitAsync(TimeSpan.FromSeconds(5));
			}
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}
}

internal sealed class SupportedLabTftpFactAttribute : FactAttribute
{
	public SupportedLabTftpFactAttribute()
	{
		if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
			Skip = "TFTP secure file validation is supported only on Windows and Linux.";
	}
}
