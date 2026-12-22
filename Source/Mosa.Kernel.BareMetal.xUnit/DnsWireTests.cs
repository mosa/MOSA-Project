// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class DnsWireTests
{
	[Fact]
	public void QueryAndCompressedAnswerRoundTrip()
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(DnsWire.TryAppendQuery(packet, 0x1234, "example.com"));
		var expected = new byte[] { 0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 7, 101, 120, 97, 109, 112, 108, 101, 3, 99, 111, 109, 0, 0, 1, 0, 1 };
		Assert.Equal(expected, packet.Buffer[packet.Offset..(packet.Offset + packet.Length)]);
		var response = new byte[expected.Length + 16];
		expected.CopyTo(response, 0);
		response[2] = 0x81;
		response[3] = 0x80;
		response[7] = 1;
		var at = expected.Length;
		response[at] = 0xC0;
		response[at + 1] = 12;
		response[at + 3] = 1;
		response[at + 5] = 1;
		response[at + 9] = 60;
		response[at + 11] = 4;
		response[at + 12] = 1;
		response[at + 13] = 2;
		response[at + 14] = 3;
		response[at + 15] = 4;
		Assert.Equal(DnsParseResult.Success, DnsWire.ParseResponse(response, 0, response.Length, 0x1234, "EXAMPLE.COM", out var address, out var ttl));
		Assert.Equal(0x01020304u, address);
		Assert.Equal(60u, ttl);
		Assert.Equal(DnsParseResult.Malformed, DnsWire.ParseResponse(response, 0, response.Length - 1, 0x1234, "example.com", out _, out _));
		Assert.Equal(DnsParseResult.Malformed, DnsWire.ParseResponse(response, 0, response.Length, 0x1235, "example.com", out _, out _));
		response[at + 1] = (byte)at;
		Assert.Equal(DnsParseResult.Malformed, DnsWire.ParseResponse(response, 0, response.Length, 0x1234, "example.com", out _, out _));
	}

	[Theory]
	[InlineData("")]
	[InlineData(".example")]
	[InlineData("example..com")]
	[InlineData("example.com.")]
	public void InvalidQueryNameDoesNotModifyPacket(string name)
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.False(DnsWire.TryAppendQuery(packet, 1, name));
		Assert.Equal(0, packet.Length);
	}
}
