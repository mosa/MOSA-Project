// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.Utility.Launcher;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class SimpleTCPTests
{
	[Fact]
	public async Task DisconnectAndDisposeReleaseTheConnection()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = (ushort)((IPEndPoint)listener.LocalEndpoint).Port;
		using var client = new SimpleTCP();
		Assert.True(client.Connect("127.0.0.1", port));
		using var peer = await listener.AcceptTcpClientAsync();
		client.Send("x");
		var buffer = new byte[1];
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		Assert.Equal(1, await peer.GetStream().ReadAsync(buffer, timeout.Token));
		Assert.Equal((byte)'x', buffer[0]);

		client.Disconnect();
		Assert.False(client.IsConnected);
		Assert.Equal(0, await peer.GetStream().ReadAsync(buffer, timeout.Token));
		client.Dispose();
	}
}
