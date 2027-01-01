// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class NetworkWireTests
{
	[Fact]
	public void ArpRequestHasExactWireFormatAndZeroPadding()
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		var source = new MacAddress(0x525400123456);
		var request = new ArpMessage(Arp.Request, source, 0x0A00020F, default, 0x0A000202);
		Assert.True(Arp.TryAppend(packet, request));
		Assert.True(Ethernet.TryPrepend(packet, new EthernetHeader(MacAddress.Broadcast, source, Ethernet.ArpType)));
		var expected = new byte[]
		{
			0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x52, 0x54, 0, 0x12, 0x34, 0x56, 8, 6,
			0, 1, 8, 0, 6, 4, 0, 1, 0x52, 0x54, 0, 0x12, 0x34, 0x56,
			10, 0, 2, 15, 0, 0, 0, 0, 0, 0, 10, 0, 2, 2,
			0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0
		};
		Assert.Equal(expected.Length, packet.Length);
		Assert.Equal(expected, packet.Buffer[packet.Offset..(packet.Offset + packet.Length)]);
		Assert.True(Ethernet.TryParse(packet.Buffer, packet.Offset, packet.Length, out var ethernet));
		Assert.Equal(Ethernet.ArpType, ethernet.EtherType);
		Assert.True(Arp.TryParse(packet.Buffer, packet.Offset + Ethernet.HeaderSize, packet.Length - Ethernet.HeaderSize, out var parsed));
		Assert.Equal(request.SenderHardware.Value, parsed.SenderHardware.Value);
		Assert.Equal(request.SenderProtocol, parsed.SenderProtocol);
		Assert.Equal(request.TargetProtocol, parsed.TargetProtocol);
		Assert.True(pool.Return(packet));
	}

	[Fact]
	public void MalformedEthernetAndArpAreRejected()
	{
		var buffer = new byte[2048];
		Assert.False(Ethernet.TryParse(null, 0, 14, out _));
		Assert.False(Ethernet.TryParse(buffer, -1, 14, out _));
		Assert.False(Ethernet.TryParse(buffer, 0, 13, out _));
		Assert.False(Ethernet.TryParse(buffer, 0, 1515, out _));
		Assert.False(Ethernet.TryParse(buffer, 2040, 14, out _));
		Assert.False(Arp.TryParse(buffer, 0, 27, out _));
		Assert.False(Arp.TryParse(buffer, 0, 28, out _));
		Assert.False(Arp.TryParse(buffer, int.MaxValue, int.MaxValue, out _));
	}

	[Fact]
	public void InternetChecksumMatchesGoldenHeaderAndOddLength()
	{
		var header = new byte[] { 0x45, 0, 0, 0x73, 0, 0, 0x40, 0, 0x40, 0x11, 0, 0, 0xC0, 0xA8, 0, 1, 0xC0, 0xA8, 0, 0xC7 };
		Assert.True(InternetChecksum.TryCompute(header, 0, header.Length, out var checksum));
		Assert.Equal(0xB861, checksum);
		Assert.True(InternetChecksum.TryCompute(new byte[] { 1, 2, 3 }, 0, 3, out checksum));
		Assert.Equal(0xFBFD, checksum);
		Assert.False(InternetChecksum.TryCompute(header, int.MaxValue, int.MaxValue, out _));
	}

	[Fact]
	public void IPv4BuildParseAndRejectInvalidPackets()
	{
		var pool = new PacketPool(1);
		var packet = pool.Rent();
		Assert.True(packet.TryAppend(12));
		Assert.True(IPv4.TryPrepend(packet, 0x0A00020F, 0x0A000202, 1, 64, 0x1234));
		Assert.Equal(IPv4ParseResult.Success, IPv4.Parse(packet.Buffer, packet.Offset, packet.Length, out var header));
		Assert.Equal(32, header.TotalLength);
		Assert.Equal(0x0A00020Fu, header.Source);
		Assert.Equal(0x0A000202u, header.Destination);
		Assert.Equal(0x40, packet.Buffer[packet.Offset + 6]);
		Assert.Equal(IPv4ParseResult.Malformed, IPv4.Parse(packet.Buffer, packet.Offset, 19, out _));
		packet.Buffer[packet.Offset + 8] ^= 1;
		Assert.Equal(IPv4ParseResult.BadChecksum, IPv4.Parse(packet.Buffer, packet.Offset, packet.Length, out _));
		packet.Buffer[packet.Offset + 8] ^= 1;
		packet.Buffer[packet.Offset + 6] = 0x20;
		packet.Buffer[packet.Offset + 10] = 0;
		packet.Buffer[packet.Offset + 11] = 0;
		InternetChecksum.TryCompute(packet.Buffer, packet.Offset, 20, out var checksum);
		packet.Buffer[packet.Offset + 10] = (byte)(checksum >> 8);
		packet.Buffer[packet.Offset + 11] = (byte)checksum;
		Assert.Equal(IPv4ParseResult.Fragment, IPv4.Parse(packet.Buffer, packet.Offset, packet.Length, out _));
		Assert.Equal(0x0A000202u, IPv4.NextHop(0x08080808, 0x0A00020F, 0xFFFFFF00, 0x0A000202));
		Assert.Equal(0x0A000203u, IPv4.NextHop(0x0A000203, 0x0A00020F, 0xFFFFFF00, 0x0A000202));
	}
}
