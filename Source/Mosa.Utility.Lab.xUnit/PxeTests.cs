// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// The ProxyDHCP adaptation, verified at the packet level: the
// response builder is a pure function of the request, so the
// per-device boot-file steering is testable without a network.
public class PxeTests
{
	private static readonly byte[] Mac = { 0x18, 0x03, 0x73, 0x4B, 0x8E, 0x1F };
	private static readonly IPAddress Server = IPAddress.Parse("192.168.1.10");

	internal static byte[] Discover(byte[] mac, int arch, int? vendorArchitecture = null)
	{
		var packet = new byte[300];
		packet[0] = 1;
		packet[1] = 1;
		packet[2] = 6;
		packet[12] = 192;
		packet[13] = 168;
		packet[14] = 1;
		packet[15] = 50;
		Array.Copy(mac, 0, packet, 28, 6);
		packet[236] = 99;
		packet[237] = 130;
		packet[238] = 83;
		packet[239] = 99;

		var options = new List<byte> { 53, 1, 1 };
		var vendor = System.Text.Encoding.ASCII.GetBytes($"PXEClient:Arch:{(vendorArchitecture ?? arch):D5}:UNDI:003000");
		options.Add(60);
		options.Add((byte)vendor.Length);
		options.AddRange(vendor);
		options.Add(93);
		options.Add(2);
		options.Add((byte)(arch >> 8));
		options.Add((byte)arch);
		options.Add(255);
		options.CopyTo(packet, 240);
		return packet;
	}

	internal static string BootFileOf(byte[] response)
	{
		var end = Array.IndexOf(response, (byte)0, 108);
		return System.Text.Encoding.ASCII.GetString(response, 108, end - 108);
	}

	[Fact]
	public void UefiClientGetsTheUefiProgram()
	{
		var response = ProxyDhcpServer.BuildResponse(Discover(Mac, 7), Server, Server, Mac,
			(uefi, _) => uefi ? "dev/instance/BOOTX64.EFI" : "dev/instance/limine-bios-pxe.bin",
			67, out _);

		Assert.NotNull(response);
		Assert.Equal("dev/instance/BOOTX64.EFI", BootFileOf(response));
	}

	[Fact]
	public void BiosClientGetsTheBiosProgram()
	{
		var response = ProxyDhcpServer.BuildResponse(Discover(Mac, 0), Server, Server, Mac,
			(uefi, _) => uefi ? "dev/instance/BOOTX64.EFI" : "dev/instance/limine-bios-pxe.bin",
			67, out _);

		Assert.NotNull(response);
		Assert.Equal("dev/instance/limine-bios-pxe.bin", BootFileOf(response));
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(7, true)]
	[InlineData(9, true)]
	public void FirmwareArchitectureOptionStillSelectsBootMode(int architecture, bool expectedUefi)
	{
		bool? observedUefi = null;
		var response = ProxyDhcpServer.BuildResponse(Discover(Mac, architecture), Server, Server, Mac,
			(uefi, _) => { observedUefi = uefi; return "boot.bin"; }, 67, out _);

		Assert.NotNull(response);
		Assert.Equal(expectedUefi, observedUefi);
	}

	[Fact]
	public void PxeRequestEventReportsRawDhcpFirmwareArchitecture()
	{
		var response = ProxyDhcpServer.BuildResponse(Discover(Mac, 9, vendorArchitecture: 7), Server, Server, Mac,
			(_, _) => "boot.efi", 67, out _, out var firmwareArchitecture);

		Assert.NotNull(response);
		Assert.Equal(9, firmwareArchitecture);
		Assert.Equal("pxe-request mac=18-03-73-4b-8e-1f arch=9", PxeService.FormatPxeRequestEvent("18-03-73-4b-8e-1f", firmwareArchitecture));
	}

	[Fact]
	public void UnstagedDeviceGetsNoAnswer()
	{
		var response = ProxyDhcpServer.BuildResponse(Discover(Mac, 7), Server, Server, Mac,
			(_, _) => null, 67, out _);

		Assert.Null(response);
	}

	[Fact]
	public void MatchTargetFindsTheMac()
	{
		var request = Discover(Mac, 7);
		Assert.Equal(Mac, ProxyDhcpServer.MatchTarget(request, new[] { Mac }));
		Assert.Null(ProxyDhcpServer.MatchTarget(request, new[] { new byte[] { 1, 2, 3, 4, 5, 6 } }));
	}

	[Theory]
	[InlineData("x64", true, "BOOTX64.EFI")]
	[InlineData("x64", false, "limine-bios-pxe.bin")]
	[InlineData("arm64", true, "BOOTAA64.EFI")]
	[InlineData("arm64", false, "BOOTAA64.EFI")]
	public void BootProgramSelection(string arch, bool uefi, string expected)
		=> Assert.Equal(expected, PxeService.BootProgramFor(arch, uefi));

	[SupportedLabTftpFact]
	public async Task TftpServesMemoryFilesWithoutPersistingThem()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabPxe-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		var fileName = "device/instance/limine.conf";
		var content = System.Text.Encoding.UTF8.GetBytes("memory configuration");
		using var probe = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		var port = ((IPEndPoint)probe.Client.LocalEndPoint).Port;
		probe.Dispose();
		using var cancellation = new CancellationTokenSource();
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var server = TftpServer.RunAsync(IPAddress.Loopback, port, root, message =>
		{
			if (message.StartsWith("[TFTP] Listening on ", StringComparison.Ordinal))
				ready.TrySetResult();
		}, cancellation.Token, openVirtualFile: name => name == fileName ? new MemoryStream(content, writable: false) : null);

		try
		{
			var startup = await Task.WhenAny(ready.Task, server).WaitAsync(TimeSpan.FromSeconds(5));
			if (startup != ready.Task)
				await server;
			await ready.Task;

			using var client = new System.Net.Sockets.UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
			var request = System.Text.Encoding.ASCII.GetBytes($"\0\u0001{fileName}\0octet\0");
			await client.SendAsync(request, new IPEndPoint(IPAddress.Loopback, port));
			var response = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(new byte[] { 0, 3, 0, 1 }, response.Buffer[..4]);
			Assert.Equal(content, response.Buffer[4..]);
			Assert.False(File.Exists(Path.Combine(root, "device", "instance", "limine.conf")));
			await client.SendAsync(new byte[] { 0, 4, 0, 1 }, response.RemoteEndPoint);
		}
		finally
		{
			cancellation.Cancel();
			await server.WaitAsync(TimeSpan.FromSeconds(5));
			Directory.Delete(root, true);
		}
	}
}
