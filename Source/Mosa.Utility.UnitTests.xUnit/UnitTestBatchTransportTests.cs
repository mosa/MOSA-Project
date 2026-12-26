// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.Utility.UnitTests;
using Mosa.Utility.UnitTests.DebugEngine;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestBatchTransportTests
{
	[Fact]
	public async Task SynchronizedTransportSkipsBootOutputAndAcceptsFragmentedMarker()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
		using var peer = await listener.AcceptTcpClientAsync();
		using var peerStream = peer.GetStream();
		var transport = new DebugServerEngine(true);
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((_, id, _) => { if (id == 0) ready.TrySetResult(); });
		transport.Stream = new DebugNetworkStream(client.Client, false);
		try
		{
			await peerStream.WriteAsync(new byte[] { 0x4D, 0x4F, 0, 0, 0, 0, 0x4D, 0x4F });
			await peerStream.WriteAsync(new byte[] { 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34 });
			Assert.Equal(new byte[5], await ReadBytes(peerStream, 5));
			await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X64AcknowledgesRepeatedReadyWithoutChangingTestFraming()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
		using var peer = await listener.AcceptTcpClientAsync();
		using var peerStream = peer.GetStream();
		var transport = new DebugServerEngine(true);
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			var readyMarker = new byte[] { 0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34 };
			for (var attempt = 0; attempt < 3; attempt++)
			{
				await peerStream.WriteAsync(readyMarker);
				Assert.Equal(new byte[5], await ReadBytes(peerStream, 5));
			}

			transport.Send([Test(1, 0x11223344)]);
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 1, 0, 0, 0, 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11 }, await ReadBytes(peerStream, 18));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X64SendsNextBatchOnlyAfterLastResponse()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
		using var peer = await listener.AcceptTcpClientAsync();
		using var peerStream = peer.GetStream();
		var transport = new DebugServerEngine(true);
		var response = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((_, id, _) => { if (id == 1) response.TrySetResult(); });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			await peerStream.WriteAsync(new byte[] { 0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34 });
			Assert.Equal(new byte[5], await ReadBytes(peerStream, 5));

			transport.Send([Test(1, 0x11223344), Test(2, 0x55667788)]);
			transport.Send([Test(3, 0x12345678)]);
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 2, 0, 0, 0, 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11, 2, 0, 0, 0, 4, 0x88, 0x77, 0x66, 0x55 }, await ReadBytes(peerStream, 27));

			await peerStream.WriteAsync(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
			await response.Task.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.False(peer.Available > 0);

			await peerStream.WriteAsync(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 1, 0, 0, 0, 3, 0, 0, 0, 4, 0x78, 0x56, 0x34, 0x12 }, await ReadBytes(peerStream, 18));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task ReconnectionDiscardsUnsentBatches()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		using var firstClient = new TcpClient();
		await firstClient.ConnectAsync(IPAddress.Loopback, port);
		using var firstPeer = await listener.AcceptTcpClientAsync();
		var transport = new DebugServerEngine(true);
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(firstClient.Client, false);

		try
		{
			transport.Send([Test(1, 0x11223344)]);
			transport.Send([Test(2, 0x55667788)]);
			await ReadBytes(firstPeer.GetStream(), 18);
			transport.Disconnect();

			using var secondClient = new TcpClient();
			await secondClient.ConnectAsync(IPAddress.Loopback, port);
			using var secondPeer = await listener.AcceptTcpClientAsync();
			transport.Stream = new DebugNetworkStream(secondClient.Client, false);
			transport.Send([Test(3, 0x12345678)]);
			Assert.Equal(new byte[] { 0, 0, 0, 0, 4, 1, 0, 0, 0, 3, 0, 0, 0, 4, 0x78, 0x56, 0x34, 0x12 }, await ReadBytes(secondPeer.GetStream(), 18));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X86KeepsUnframedImmediateSends()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
		using var peer = await listener.AcceptTcpClientAsync();
		var transport = new DebugServerEngine();
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			transport.Send([Test(1, 0x11223344)]);
			transport.Send([Test(2, 0x55667788)]);
			Assert.Equal(new byte[] { 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11, 2, 0, 0, 0, 4, 0x88, 0x77, 0x66, 0x55 }, await ReadBytes(peer.GetStream(), 18));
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

	private static async Task<byte[]> ReadBytes(Stream stream, int count)
	{
		var bytes = new byte[count];
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		await stream.ReadExactlyAsync(bytes, timeout.Token);
		return bytes;
	}
}
