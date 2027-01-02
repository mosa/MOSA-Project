// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class SocketTestSessionTests
{
	[Fact]
	public async Task ReportsActualEndpointAndReleasesItOnShutdown()
	{
		IPEndPoint endpoint;

		await using (var session = new SocketTestSession())
		{
			await session.StartAsync(RunUdpServer);
			endpoint = session.EndPoint;
			Assert.Equal(IPAddress.Loopback, endpoint.Address);
			Assert.NotEqual(0, endpoint.Port);
		}

		using var rebound = new UdpClient(endpoint);
		Assert.Equal(endpoint, rebound.Client.LocalEndPoint);
	}

	[Fact]
	public async Task PropagatesStartupFailureWithoutWaitingForDeadline()
	{
		var failure = new IOException("startup failed");
		var session = new SocketTestSession();
		var exception = await Assert.ThrowsAsync<IOException>(() => session.StartAsync((_, log, _) =>
		{
			log("binding failed");
			return Task.FromException(failure);
		}));

		Assert.Same(failure, exception);
		Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => session.DisposeAsync().AsTask()));
	}

	[Fact]
	public async Task RejectsServerExitBeforeReadiness()
	{
		await using var session = new SocketTestSession();
		var exception = await Assert.ThrowsAsync<IOException>(() =>
			session.StartAsync((_, _, _) => Task.CompletedTask));

		Assert.Contains("before reporting readiness", exception.Message);
	}

	[Fact]
	public async Task ServerFailureCancelsCompetingReceiveAndPreservesException()
	{
		var failure = new IOException("server failed after readiness");
		var fail = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var session = new SocketTestSession();
		await session.StartAsync(async (ready, _, token) =>
		{
			ready(new IPEndPoint(IPAddress.Loopback, 12345));
			await fail.Task.WaitAsync(token);
			throw failure;
		});
		using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		var receive = session.ReceiveAsync(receiver);
		fail.SetResult();

		Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => receive));
		Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => session.DisposeAsync().AsTask()));

		using var sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
		await sender.SendAsync(new byte[] { 43 }, (IPEndPoint)receiver.Client.LocalEndPoint, timeout.Token);
		var packet = await receiver.ReceiveAsync(timeout.Token);
		Assert.Equal(new byte[] { 43 }, packet.Buffer);
	}

	[Fact]
	public async Task ReceiveTimeoutIncludesDiagnosticsAndCancelsUnderlyingReceive()
	{
		await using var session = new SocketTestSession(timeout: TimeSpan.FromMilliseconds(100));
		using var receiver = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		using var sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		session.Log("transfer failed before sending data");
		var exception = await Assert.ThrowsAsync<TimeoutException>(() => session.ReceiveAsync(receiver));

		Assert.Contains("UDP receive", exception.Message);
		Assert.Contains("transfer failed before sending data", exception.Message);
		Assert.IsAssignableFrom<OperationCanceledException>(exception.InnerException);

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
		await sender.SendAsync(new byte[] { 42 }, (IPEndPoint)receiver.Client.LocalEndPoint, timeout.Token);
		var packet = await receiver.ReceiveAsync(timeout.Token);
		Assert.Equal(new byte[] { 42 }, packet.Buffer);
	}

	[Fact]
	public async Task AcceptTimeoutCancelsUnderlyingAccept()
	{
		await using var session = new SocketTestSession(timeout: TimeSpan.FromMilliseconds(100));
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		await Assert.ThrowsAsync<TimeoutException>(() => session.AcceptAsync(listener));

		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
		using var client = new TcpClient();
		var endpoint = (IPEndPoint)listener.LocalEndpoint;
		await client.ConnectAsync(endpoint.Address, endpoint.Port, timeout.Token);
		using var peer = await listener.AcceptTcpClientAsync(timeout.Token);
		Assert.True(peer.Connected);
	}

	[Fact]
	public async Task ConnectAcceptAndReadLineUseSharedDeadline()
	{
		await using var session = new SocketTestSession();
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		using var reader = new StreamReader(client.GetStream());

		await session.RunAsync("write greeting", token => peer.GetStream().WriteAsync("ready\n"u8.ToArray(), token).AsTask());
		Assert.Equal("ready", await session.ReadLineAsync(reader));
	}

	[Fact]
	public async Task ConnectionRefusedPreservesSocketErrorInsteadOfTimingOut()
	{
		await using var session = new SocketTestSession();
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var endpoint = (IPEndPoint)listener.LocalEndpoint;

		// A bound, non-listening socket may drop connection attempts on macOS.
		listener.Stop();
		using var client = new TcpClient();
		var exception = await Assert.ThrowsAsync<SocketException>(() => session.ConnectAsync(client, endpoint));

		Assert.Equal(SocketError.ConnectionRefused, exception.SocketErrorCode);
		Assert.False(client.Connected);
	}

	[Fact]
	public async Task PeerDisconnectReturnsEndOfStreamInsteadOfTimingOut()
	{
		await using var session = new SocketTestSession();
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		using var reader = new StreamReader(client.GetStream());
		peer.Client.Shutdown(SocketShutdown.Send);

		Assert.Null(await session.ReadLineAsync(reader));
	}

	[Fact]
	public async Task ReadLineTimeoutCancelsUnderlyingRead()
	{
		await using var session = new SocketTestSession();
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		using var reader = new StreamReader(client.GetStream());
		await using var stalled = new SocketTestSession(timeout: TimeSpan.FromMilliseconds(100));
		var exception = await Assert.ThrowsAsync<TimeoutException>(() => stalled.ReadLineAsync(reader));

		Assert.Contains("TCP line receive", exception.Message);
		await session.RunAsync("write after cancelled read", token => peer.GetStream().WriteAsync("next\n"u8.ToArray(), token).AsTask());
		Assert.Equal("next", await session.ReadLineAsync(reader));
	}

	[Fact]
	public async Task ExpiredDeadlineIsNotRenewedByAnotherOperation()
	{
		await using var session = new SocketTestSession(timeout: TimeSpan.FromMilliseconds(100));
		await Assert.ThrowsAsync<TimeoutException>(() => session.RunAsync("wait for deadline", token => Task.Delay(Timeout.InfiniteTimeSpan, token)));
		var invoked = false;
		await Assert.ThrowsAsync<TimeoutException>(() => session.RunAsync("operation after deadline", _ =>
		{
			invoked = true;
			return Task.FromResult(42);
		}));

		Assert.False(invoked);
	}

	[Fact]
	public async Task TftpRetransmitsLostInitialRequestAndPinsTransferEndpoint()
	{
		await using var session = new SocketTestSession();
		var request = new byte[] { 0, 1, (byte)'x', 0, (byte)'o', 0 };
		var response = new byte[] { 0, 3, 0, 1, 42 };
		var attempts = 0;
		var acknowledged = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

		await session.StartAsync(async (ready, log, token) =>
		{
			using var listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
			using var transfer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
			ready((IPEndPoint)listener.Client.LocalEndPoint);

			try
			{
				var lost = await listener.ReceiveAsync(token);
				Assert.Equal(request, lost.Buffer);
				attempts++;
				var repeated = await listener.ReceiveAsync(token);
				Assert.Equal(request, repeated.Buffer);
				Assert.Equal(lost.RemoteEndPoint, repeated.RemoteEndPoint);
				attempts++;
				await transfer.SendAsync(response, repeated.RemoteEndPoint, token);
				var ack = await transfer.ReceiveAsync(token);
				acknowledged.TrySetResult(ack.Buffer);

				// A competing transfer ID must not contaminate the selected transfer.
				await listener.SendAsync(new byte[] { 99 }, repeated.RemoteEndPoint, token);
				await transfer.SendAsync(new byte[] { 0, 3, 0, 2, 43 }, repeated.RemoteEndPoint, token);
				await Task.Delay(Timeout.InfiniteTimeSpan, token);
			}
			catch (OperationCanceledException) when (token.IsCancellationRequested)
			{
				log("fake TFTP server stopped");
			}
		});

		using var client = new TftpTestClient(session);
		var packet = await client.RequestAsync(request);
		Assert.Equal(response, packet.Buffer);
		Assert.NotEqual(session.EndPoint.Port, packet.RemoteEndPoint.Port);
		await client.SendAsync(new byte[] { 0, 4, 0, 1 });
		Assert.Equal(new byte[] { 0, 4, 0, 1 }, await session.RunAsync("fake server ACK", token => acknowledged.Task.WaitAsync(token)));
		var next = await client.ReceiveAsync();
		Assert.Equal(new byte[] { 0, 3, 0, 2, 43 }, next.Buffer);
		Assert.Equal(packet.RemoteEndPoint, next.RemoteEndPoint);
		Assert.Equal(2, attempts);
		await Assert.ThrowsAsync<InvalidOperationException>(() => client.RequestAsync(request));
	}

	[Fact]
	public async Task TftpMissingResponseFailsWithRequestDiagnostics()
	{
		await using var session = new SocketTestSession(timeout: TimeSpan.FromMilliseconds(100));
		await session.StartAsync(RunUdpServer);
		using var client = new TftpTestClient(session);
		var exception = await Assert.ThrowsAsync<TimeoutException>(() => client.RequestAsync(new byte[] { 0, 1, 0, 0 }));

		Assert.Contains("TFTP first response", exception.Message);
		Assert.Contains("attempt 1", exception.Message);
	}

	private static async Task RunUdpServer(Action<IPEndPoint> ready, Action<string> log, CancellationToken token)
	{
		using var listener = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		ready((IPEndPoint)listener.Client.LocalEndPoint);

		try
		{
			while (true)
				await listener.ReceiveAsync(token);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			log("UDP test server stopped");
		}
	}
}
