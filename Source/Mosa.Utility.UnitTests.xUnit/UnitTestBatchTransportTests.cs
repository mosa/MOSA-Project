// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Mosa.Utility.UnitTests;
using Mosa.Utility.UnitTests.DebugEngine;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestBatchTransportTests
{
	private readonly ITestOutputHelper output;

	public UnitTestBatchTransportTests(ITestOutputHelper output) => this.output = output;

	[Fact]
	public async Task SynchronizedTransportSkipsBootOutputAndAcceptsFragmentedMarker()
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		using var peerStream = peer.GetStream();
		var transport = new DebugServerEngine(true);
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((_, id, _) => { if (id == 0) ready.TrySetResult(); });
		transport.Stream = new DebugNetworkStream(client.Client, false);
		try
		{
			await Write(session, peerStream, new byte[] { 0x4D, 0x4F, 0, 0, 0, 0, 0x4D, 0x4F });
			await Write(session, peerStream, new byte[] { 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34 });
			Assert.Equal(new byte[5], await ReadBytes(session, peerStream, 5));
			await session.RunAsync("ready dispatch", token => ready.Task.WaitAsync(token));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X64AcknowledgesRepeatedReadyWithoutChangingTestFraming()
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		using var peerStream = peer.GetStream();
		var transport = new DebugServerEngine(true);
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			var readyMarker = new byte[] { 0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34 };
			for (var attempt = 0; attempt < 3; attempt++)
			{
				await Write(session, peerStream, readyMarker);
				Assert.Equal(new byte[5], await ReadBytes(session, peerStream, 5));
			}

			transport.Send([Test(1, 0x11223344)]);
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 1, 0, 0, 0, 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11 }, await ReadBytes(session, peerStream, 18));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X64SendsNextBatchOnlyAfterLastResponse()
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		using var peerStream = peer.GetStream();
		var transport = new DebugServerEngine(true);
		var response = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((_, id, _) => { if (id == 1) response.TrySetResult(); });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			await Write(session, peerStream, new byte[] { 0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34 });
			Assert.Equal(new byte[5], await ReadBytes(session, peerStream, 5));

			transport.Send([Test(1, 0x11223344), Test(2, 0x55667788)]);
			transport.Send([Test(3, 0x12345678)]);
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 2, 0, 0, 0, 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11, 2, 0, 0, 0, 4, 0x88, 0x77, 0x66, 0x55 }, await ReadBytes(session, peerStream, 27));

			await Write(session, peerStream, new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
			await session.RunAsync("response dispatch", token => response.Task.WaitAsync(token));
			Assert.False(peer.Available > 0);

			await Write(session, peerStream, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 1, 0, 0, 0, 3, 0, 0, 0, 4, 0x78, 0x56, 0x34, 0x12 }, await ReadBytes(session, peerStream, 18));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task ReconnectionDiscardsUnsentBatches()
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		using var firstClient = new TcpClient();
		await session.ConnectAsync(firstClient, new IPEndPoint(IPAddress.Loopback, port));
		using var firstPeer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		var transport = new DebugServerEngine(true);
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(firstClient.Client, false);

		try
		{
			transport.Send([Test(1, 0x11223344)]);
			transport.Send([Test(2, 0x55667788)]);
			await ReadBytes(session, firstPeer.GetStream(), 18);
			transport.Disconnect();

			using var secondClient = new TcpClient();
			await session.ConnectAsync(secondClient, new IPEndPoint(IPAddress.Loopback, port));
			using var secondPeer = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			transport.Stream = new DebugNetworkStream(secondClient.Client, false);
			transport.Send([Test(3, 0x12345678)]);
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 1, 0, 0, 0, 3, 0, 0, 0, 4, 0x78, 0x56, 0x34, 0x12 }, await ReadBytes(session, secondPeer.GetStream(), 18));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X86KeepsUnframedImmediateSends()
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		var transport = new DebugServerEngine();
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			transport.Send([Test(1, 0x11223344)]);
			transport.Send([Test(2, 0x55667788)]);
			Assert.Equal(new byte[] { 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11, 2, 0, 0, 0, 4, 0x88, 0x77, 0x66, 0x55 }, await ReadBytes(session, peer.GetStream(), 18));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	private static UnitTest Test(int id, int data) => new(new UnitTestInfo(), new LinkerMethodInfo())
	{
		UnitTestID = id,
		SerializedUnitTest = [data]
	};

	private static Task Write(SocketTestSession session, Stream stream, ReadOnlyMemory<byte> bytes)
		=> session.RunAsync("peer send", token => stream.WriteAsync(bytes, token).AsTask());

	private static async Task<byte[]> ReadBytes(SocketTestSession session, Stream stream, int count)
	{
		var bytes = new byte[count];
		await session.RunAsync($"peer receive of {count} bytes", token => stream.ReadExactlyAsync(bytes, token).AsTask());
		return bytes;
	}
}
