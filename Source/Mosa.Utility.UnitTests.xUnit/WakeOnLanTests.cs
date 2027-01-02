// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Mosa.Utility.HardwareDebugger;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class WakeOnLanTests
{
	[Fact]
	public async Task SendsExactMagicPacketForEachConfiguredTarget()
	{
		await using var session = new SocketTestSession();
		using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		var port = ((IPEndPoint)receiver.Client.LocalEndPoint).Port;
		var targets = ProxyDhcpServer.ParseTargetMacs("020000000001,020000000002");

		foreach (var target in targets)
		{
			await session.RunAsync("Wake-on-LAN send", token => WakeOnLan.SendAsync(target, IPAddress.Loopback, port, IPAddress.Loopback, token));
			var received = await session.ReceiveAsync(receiver);
			Assert.Equal(102, received.Buffer.Length);
			Assert.Equal(Enumerable.Repeat((byte)255, 6), received.Buffer.Take(6));
			for (var repetition = 0; repetition < 16; repetition++)
				Assert.Equal(target.GetAddressBytes(), received.Buffer.AsSpan(6 + repetition * 6, 6).ToArray());
		}
	}
}
