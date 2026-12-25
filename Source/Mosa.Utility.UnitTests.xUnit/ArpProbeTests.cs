// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using Mosa.Utility.HardwareServices;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class ArpProbeTests
{
	[Fact]
	public void SuccessfulResolutionReturnsExactMac()
	{
		var bytes = new byte[] { 2, 3, 4, 5, 6, 7, 0, 0 };

		Assert.Equal(new PhysicalAddress(bytes[..6]), ArpProbe.InterpretResponse(0, bytes, 6));
	}

	[Theory]
	[InlineData(67)]
	[InlineData(1168)]
	public void UnresolvedAddressIsNotPowerOffEvidence(int error)
	{
		Assert.Null(ArpProbe.InterpretResponse((uint)error, new byte[8], 6));
	}

	[Theory]
	[InlineData(5)]
	[InlineData(31)]
	[InlineData(87)]
	public void NativeFailuresAreReported(int error)
	{
		var exception = Assert.Throws<Win32Exception>(() => ArpProbe.InterpretResponse((uint)error, new byte[8], 6));

		Assert.Equal(error, exception.NativeErrorCode);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(5)]
	[InlineData(7)]
	public void InvalidMacLengthIsReported(int length)
	{
		Assert.Throws<InvalidOperationException>(() => ArpProbe.InterpretResponse(0, new byte[] { 2, 3, 4, 5, 6, 7, 0, 0 }, (uint)length));
	}

	[Theory]
	[InlineData("000000000000")]
	[InlineData("010203040506")]
	public void InvalidMacIsReported(string mac)
	{
		Assert.Throws<InvalidOperationException>(() => ArpProbe.InterpretResponse(0, PhysicalAddress.Parse(mac).GetAddressBytes(), 6));
	}

	[Theory]
	[InlineData("0.0.0.0")]
	[InlineData("255.255.255.255")]
	[InlineData("224.0.0.1")]
	[InlineData("127.0.0.1")]
	[InlineData("::1")]
	public async Task InvalidDestinationIsRejectedBeforeNetworkAccess(string address)
	{
		await Assert.ThrowsAsync<ArgumentException>(() => ArpProbe.ResolveAsync(IPAddress.Parse(address), IPAddress.Any, CancellationToken.None));
	}

	[Theory]
	[InlineData("::")]
	[InlineData("224.0.0.1")]
	[InlineData("255.255.255.255")]
	public async Task InvalidSourceIsRejectedBeforeNetworkAccess(string source)
	{
		await Assert.ThrowsAsync<ArgumentException>(() => ArpProbe.ResolveAsync(IPAddress.Parse("192.0.2.2"), IPAddress.Parse(source), CancellationToken.None));
	}

	[Fact]
	public void NativeCacheReadHonorsPlatformSupport()
	{
		if (OperatingSystem.IsWindows())
			Assert.Empty(ArpProbe.FindCachedAddresses([]));
		else
			Assert.Throws<PlatformNotSupportedException>(() => ArpProbe.FindCachedAddresses([]));
	}

	[Fact]
	public void CacheFiltersAllowedMacsAndIncompleteEntriesAndDeduplicates()
	{
		var targets = ProxyDhcpServer.ParseTargetMacs("020000000001,020000000002");
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write(5u);
		WriteRow(writer, "020000000001", "192.0.2.2", 3);
		WriteRow(writer, "020000000002", "192.0.2.3", 4);
		WriteRow(writer, "020000000003", "192.0.2.4", 3);
		WriteRow(writer, "020000000001", "192.0.2.5", 2);
		WriteRow(writer, "020000000001", "192.0.2.2", 3);

		Assert.Equal(new[] { IPAddress.Parse("192.0.2.2"), IPAddress.Parse("192.0.2.3") },
			ArpProbe.ReadCachedAddresses(stream.ToArray(), targets));
	}

	[Fact]
	public void EmptyCacheDoesNotInventTargetAddresses()
	{
		Assert.Empty(ArpProbe.ReadCachedAddresses(new byte[4], ProxyDhcpServer.ParseTargetMacs("020000000001")));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(3)]
	[InlineData(27)]
	public void TruncatedCacheIsReported(int length)
	{
		var bytes = new byte[length];
		if (length >= 4)
			BitConverter.GetBytes(1u).CopyTo(bytes, 0);

		Assert.Throws<InvalidOperationException>(() => ArpProbe.ReadCachedAddresses(bytes, []));
	}

	private static void WriteRow(BinaryWriter writer, string mac, string ip, uint type)
	{
		writer.Write(1u);
		writer.Write(6u);
		writer.Write(PhysicalAddress.Parse(mac).GetAddressBytes());
		writer.Write((ushort)0);
		writer.Write(IPAddress.Parse(ip).GetAddressBytes());
		writer.Write(type);
	}
}
