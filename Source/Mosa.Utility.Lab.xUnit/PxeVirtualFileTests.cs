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
			var device = host.Devices.Register(new DeviceConfig { Name = "physical", Mac = "18-03-73-4b-8e-1f", Kind = "physical", Arch = "x64" });
			var mac = MacAddress.ParseBytes(device.Mac);
			var bootPath = $"{Path.GetFileName(device.Folder)}/instance/limine-bios-pxe.bin";

			Assert.Null(host.Pxe.BootFileFor(mac, false));
			Assert.Null(host.Pxe.OpenVirtualFile(bootPath));
			Directory.CreateDirectory(device.InstanceFolder);
			device.LastInstance = new ImageInstance(device.InstanceFolder, "kernel", false, 0);
			host.Pxe.CopyBootPrograms(device);
			Assert.Equal(bootPath, host.Pxe.BootFileFor(mac, false));
			Assert.True(File.Exists(Path.Combine(device.InstanceFolder, "BOOTX64.EFI")));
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
}

internal sealed class SupportedLabTftpFactAttribute : FactAttribute
{
	public SupportedLabTftpFactAttribute()
	{
		if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
			Skip = "TFTP secure file validation is supported only on Windows and Linux.";
	}
}
