// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class LabSocketExtensionsTests
{
	private readonly ITestOutputHelper output;

	public LabSocketExtensionsTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public async Task BlockingGreetingDeadlineClosesTheServerAndFinishesTheWorker()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		await using var session = new SocketTestSession(output.WriteLine, TimeSpan.FromMilliseconds(100));
		var finished = false;

		await Assert.ThrowsAsync<TimeoutException>(() => session.RunBlockingAsync("silent greeting", listener, () =>
		{
			try
			{
				using var client = new LabClient("127.0.0.1", port);
			}
			finally
			{
				finished = true;
			}
		}));

		Assert.True(finished);
	}

	[Fact]
	public async Task BlockingCommandDeadlineClosesTheClientAndFinishesTheWorker()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		await using var setup = new SocketTestSession(output.WriteLine);
		var accept = setup.AcceptAsync(listener);
		var connect = Task.Run(() => new LabClient("127.0.0.1", port));
		using var peer = await accept;
		await setup.RunAsync("greeting send", token => peer.GetStream().WriteAsync("* lab ready instance=test\n"u8.ToArray(), token).AsTask());
		using var client = await setup.RunAsync("client greeting", token => connect.WaitAsync(token));
		await using var session = new SocketTestSession(output.WriteLine, TimeSpan.FromMilliseconds(100));
		var finished = false;

		await Assert.ThrowsAsync<TimeoutException>(() => session.RunBlockingAsync("unanswered command", client, () =>
		{
			try
			{
				client.Execute("status");
			}
			finally
			{
				finished = true;
			}
		}));

		Assert.True(finished);
	}
}
