// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Mosa.Utility.Launcher;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.UnitTests.xUnit;

public class SimpleTCPTests
{
	private readonly ITestOutputHelper output;

	public SimpleTCPTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public async Task DisconnectAndDisposeReleaseTheConnection()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
		using var client = new SimpleTCP();
		await using var session = new SocketTestSession(output.WriteLine);
		Assert.True(await session.RunAsync("serial connect", token => Task.Run(() => client.Connect("127.0.0.1", port), token).WaitAsync(token)));
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		client.Send("x");
		var buffer = new byte[1];
		Assert.Equal(1, await session.RunAsync("peer receive", token => peer.GetStream().ReadAsync(buffer, token).AsTask()));
		Assert.Equal((byte)'x', buffer[0]);

		client.Disconnect();
		Assert.False(client.IsConnected);
		Assert.Equal(0, await session.RunAsync("peer receive", token => peer.GetStream().ReadAsync(buffer, token).AsTask()));
		client.Dispose();
	}
}
