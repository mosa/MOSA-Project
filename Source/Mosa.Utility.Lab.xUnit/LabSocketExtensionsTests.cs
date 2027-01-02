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
		using var cancellation = new CancellationTokenSource();
		await using var setup = new SocketTestSession(output.WriteLine);
		await using var session = new SocketTestSession(output.WriteLine, cancellation: cancellation.Token);
		var finished = false;
		var operation = session.RunBlockingAsync("silent greeting", listener, () =>
		{
			try
			{
				using var client = new LabClient("127.0.0.1", port);
			}
			finally
			{
				finished = true;
			}
		});

		try
		{
			using var peer = await setup.AcceptAsync(listener);
			using var registration = cancellation.Token.Register(peer.Dispose);
			cancellation.Cancel();
			await Assert.ThrowsAsync<TimeoutException>(() => operation);
			Assert.True(finished);
		}
		finally
		{
			cancellation.Cancel();
			listener.Stop();
		}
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
		using var cancellation = new CancellationTokenSource();
		await using var session = new SocketTestSession(output.WriteLine, cancellation: cancellation.Token);
		using var reader = new StreamReader(peer.GetStream());
		var finished = false;
		var operation = session.RunBlockingAsync("unanswered command", client, () =>
		{
			try
			{
				client.Execute("status");
			}
			finally
			{
				finished = true;
			}
		});

		try
		{
			Assert.Equal("status", await setup.ReadLineAsync(reader));
			cancellation.Cancel();
			await Assert.ThrowsAsync<TimeoutException>(() => operation);
			Assert.True(finished);
		}
		finally
		{
			cancellation.Cancel();
		}

	}
}
