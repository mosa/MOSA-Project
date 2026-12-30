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

	private static byte[] Discover(byte[] mac, int arch)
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
		var vendor = System.Text.Encoding.ASCII.GetBytes($"PXEClient:Arch:{arch:D5}:UNDI:003000");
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

	private static string BootFileOf(byte[] response)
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
}
