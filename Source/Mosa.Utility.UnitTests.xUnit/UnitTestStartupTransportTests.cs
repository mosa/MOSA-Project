// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Mosa.Utility.UnitTests;
using Mosa.Utility.UnitTests.DebugEngine;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestStartupTransportTests
{
	private readonly ITestOutputHelper output;

	public UnitTestStartupTransportTests(ITestOutputHelper output) => this.output = output;

	private static readonly byte[] ReadyMarker = [0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x33, 0x32];

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(11)]
	[InlineData(2007)]
	public async Task X86DiscardsBootBytesAndAcceptsFragmentedReady(int bootBytes)
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		var transport = new DebugServerEngine(synchronizeX86Startup: true);
		var ready = new TaskCompletionSource<ulong>(TaskCreationOptions.RunContinuationsAsynchronously);
		var result = new TaskCompletionSource<ulong>(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((_, id, value) =>
		{
			if (id == 0) ready.TrySetResult(value);
			if (id == 7) result.TrySetResult(value);
		});
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			var stream = peer.GetStream();
			await Write(session, stream, Enumerable.Repeat((byte)0x41, bootBytes).ToArray());
			await Write(session, stream, ReadyMarker.AsMemory(0, 5));
			await Write(session, stream, ReadyMarker.AsMemory(5));
			Assert.Equal(new byte[5], await ReadBytes(session, stream, 5));
			Assert.Equal(0x323354494E554F4Dul, await session.RunAsync("ready dispatch", token => ready.Task.WaitAsync(token)));

			await Write(session, stream, new byte[] { 7, 0, 0, 0, 42, 0, 0, 0, 0, 0, 0, 0 });
			Assert.Equal(42ul, await session.RunAsync("result dispatch", token => result.Task.WaitAsync(token)));
			Assert.Contains($"Received serial bytes: {bootBytes + 24};", transport.ReceiveDiagnostics);
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X86AcknowledgesRepeatedReadyWithoutChangingTestFraming()
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await session.ConnectAsync(client, (IPEndPoint)listener.LocalEndpoint);
		using var peer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		var transport = new DebugServerEngine(synchronizeX86Startup: true);
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			var stream = peer.GetStream();
			for (var attempt = 0; attempt < 3; attempt++)
			{
				await Write(session, stream, ReadyMarker);
				Assert.Equal(new byte[5], await ReadBytes(session, stream, 5));
			}

			transport.Send([new UnitTest(new UnitTestInfo(), new LinkerMethodInfo())
			{
				UnitTestID = 1,
				SerializedUnitTest = [0x11223344]
			}]);
			Assert.Equal(new byte[] { 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11 }, await ReadBytes(session, stream, 9));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X86ReconnectionResetsPartialMarkerAndReceiveDiagnostics()
	{
		await using var session = new SocketTestSession(output.WriteLine);
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		using var firstClient = new TcpClient();
		await session.ConnectAsync(firstClient, new IPEndPoint(IPAddress.Loopback, port));
		using var firstPeer = await session.AcceptAsync(listener);
		session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
		var transport = new DebugServerEngine(synchronizeX86Startup: true);
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((_, id, _) => { if (id == 0) ready.TrySetResult(); });
		transport.Stream = new DebugNetworkStream(firstClient.Client, false);

		try
		{
			await Write(session, firstPeer.GetStream(), ReadyMarker.AsMemory(0, 5));
			firstPeer.Client.Shutdown(SocketShutdown.Send);
			await session.RunAsync("serial disconnect", async token =>
			{
				while (transport.IsConnected)
					await Task.Delay(20, token);
			});

			Assert.False(ready.Task.IsCompleted);
			Assert.Contains("Received serial bytes: 5;", transport.ReceiveDiagnostics);
			Assert.Contains("Serial stream closed by the guest.", transport.ReceiveDiagnostics);
			transport.Disconnect();

			using var secondClient = new TcpClient();
			await session.ConnectAsync(secondClient, new IPEndPoint(IPAddress.Loopback, port));
			using var secondPeer = await session.AcceptAsync(listener);
			session.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
			transport.Stream = new DebugNetworkStream(secondClient.Client, false);
			Assert.Equal("Received serial bytes: 0; receive error: none.", transport.ReceiveDiagnostics);
			await Write(session, secondPeer.GetStream(), ReadyMarker);
			Assert.Equal(new byte[5], await ReadBytes(session, secondPeer.GetStream(), 5));
			await session.RunAsync("ready dispatch", token => ready.Task.WaitAsync(token));
			Assert.Equal("Received serial bytes: 12; receive error: none.", transport.ReceiveDiagnostics);
		}
		finally
		{
			transport.Disconnect();
		}
	}

	private static Task Write(SocketTestSession session, Stream stream, ReadOnlyMemory<byte> bytes)
		=> session.RunAsync("peer send", token => stream.WriteAsync(bytes, token).AsTask());

	private static async Task<byte[]> ReadBytes(SocketTestSession session, Stream stream, int count)
	{
		var bytes = new byte[count];
		await session.RunAsync($"peer receive of {count} bytes", token => stream.ReadExactlyAsync(bytes, token).AsTask());
		return bytes;
	}
}
