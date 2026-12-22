// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class NetworkTransportWireTests
{
	[Fact]
	public void UdpBuildsAndValidatesPseudoHeaderChecksum()
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(3));
		packet.Buffer[packet.Offset] = 0x61;
		packet.Buffer[packet.Offset + 1] = 0x62;
		packet.Buffer[packet.Offset + 2] = 0x63;
		Assert.True(Udp.TryPrepend(packet, 1234, 53, 0x0A00020F, 0x0A000203));
		Assert.Equal(new byte[] { 4, 0xD2, 0, 53, 0, 11, 0x1E, 0x5D, 0x61, 0x62, 0x63 }, packet.Buffer[packet.Offset..(packet.Offset + packet.Length)]);
		Assert.Equal(UdpParseResult.Success, Udp.Parse(packet.Buffer, packet.Offset, packet.Length, 0x0A00020F, 0x0A000203, out var header));
		Assert.Equal(1234, header.SourcePort);
		Assert.Equal(53, header.DestinationPort);
		Assert.Equal(UdpParseResult.BadChecksum, Udp.Parse(packet.Buffer, packet.Offset, packet.Length, 0x0A00020E, 0x0A000203, out _));
		Assert.Equal(UdpParseResult.Malformed, Udp.Parse(packet.Buffer, packet.Offset, 7, 0, 0, out _));
		packet.Buffer[packet.Offset + 5] = 12;
		Assert.Equal(UdpParseResult.Malformed, Udp.Parse(packet.Buffer, packet.Offset, packet.Length, 0, 0, out _));
	}

	[Fact]
	public void IcmpEchoReplyHasExpectedChecksumAndRejectsDamage()
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(2));
		packet.Buffer[packet.Offset] = 0xAB;
		packet.Buffer[packet.Offset + 1] = 0xCD;
		Assert.True(Icmp.TryPrependEcho(packet, Icmp.EchoReply, 0x1234, 1));
		Assert.Equal(new byte[] { 0, 0, 0x41, 0xFD, 0x12, 0x34, 0, 1, 0xAB, 0xCD }, packet.Buffer[packet.Offset..(packet.Offset + packet.Length)]);
		Assert.Equal(IcmpParseResult.Success, Icmp.ParseEcho(packet.Buffer, packet.Offset, packet.Length, out var header));
		Assert.Equal(0x1234, header.Identifier);
		Assert.Equal(1, header.Sequence);
		packet.Buffer[packet.Offset + 9] ^= 1;
		Assert.Equal(IcmpParseResult.BadChecksum, Icmp.ParseEcho(packet.Buffer, packet.Offset, packet.Length, out _));
		Assert.Equal(IcmpParseResult.Malformed, Icmp.ParseEcho(packet.Buffer, packet.Offset, 7, out _));
	}
}
