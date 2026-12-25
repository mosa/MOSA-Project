// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Text;
using Mosa.Utility.HardwareServices;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class ProxyDhcpTargetTests
{
	[Fact]
	public void ParsesMultipleMacsAndDeduplicatesEquivalentNotation()
	{
		var targets = ProxyDhcpServer.ParseTargetMacs("02:00:00:00:00:01, 02-00-00-00-00-02,020000000001");
		Assert.Equal(2, targets.Length);
		Assert.Equal("020000000001", targets[0].ToString());
		Assert.Equal("020000000002", targets[1].ToString());
	}

	[Theory]
	[InlineData("")]
	[InlineData("020000000001,")]
	[InlineData("000000000000")]
	[InlineData("010000000001")]
	[InlineData("FFFFFFFFFFFF")]
	[InlineData("020000000001,not-a-mac")]
	public void RejectsInvalidOrNonUnicastTargets(string value)
	{
		Assert.ThrowsAny<ArgumentException>(() => ProxyDhcpServer.ParseTargetMacs(value));
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void RespondsToEitherTargetUsingItsOwnClientAddress(int lastByte)
	{
		var macs = ProxyDhcpServer.ParseTargetMacs("020000000001,020000000002").Select(mac => mac.GetAddressBytes()).ToArray();
		var request = CreateDiscover((byte)lastByte);
		var matched = ProxyDhcpServer.MatchTarget(request, macs);
		Assert.NotNull(matched);
		Assert.Equal((byte)lastByte, matched[5]);
		var server = IPAddress.Parse("192.0.2.1");
		var response = ProxyDhcpServer.BuildResponse(request, server, server, matched, "boot.kpxe", "boot.efi", "boot.ipxe", 67, out var destination);
		Assert.NotNull(response);
		Assert.Equal(matched, response.AsSpan(28, 6).ToArray());
		Assert.Equal("boot.kpxe", Encoding.ASCII.GetString(response, 108, 9));
		Assert.Equal(new IPEndPoint(IPAddress.Broadcast, 68), destination);
	}

	[Fact]
	public void IgnoresOtherClientsAndTruncatedPackets()
	{
		var macs = ProxyDhcpServer.ParseTargetMacs("020000000001,020000000002").Select(mac => mac.GetAddressBytes()).ToArray();
		Assert.Null(ProxyDhcpServer.MatchTarget(CreateDiscover(3), macs));
		Assert.Null(ProxyDhcpServer.MatchTarget(new byte[33], macs));
	}

	private static byte[] CreateDiscover(byte lastByte)
	{
		var request = new byte[240];
		request[0] = request[1] = 1;
		request[2] = 6;
		request[28] = 2;
		request[33] = lastByte;
		request[236] = 99;
		request[237] = 130;
		request[238] = 83;
		request[239] = 99;
		var result = new List<byte>(request) { 53, 1, 1, 60, 9 };
		result.AddRange(Encoding.ASCII.GetBytes("PXEClient"));
		result.Add(255);
		return result.ToArray();
	}
}
