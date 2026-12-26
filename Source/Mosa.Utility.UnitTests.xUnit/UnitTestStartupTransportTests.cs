// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.Utility.UnitTests;
using Mosa.Utility.UnitTests.DebugEngine;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestStartupTransportTests
{
	private static readonly byte[] ReadyMarker = [0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x33, 0x32];

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(11)]
	[InlineData(2007)]
	public async Task X86DiscardsBootBytesAndAcceptsFragmentedReady(int bootBytes)
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
		using var peer = await listener.AcceptTcpClientAsync();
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
			await stream.WriteAsync(Enumerable.Repeat((byte)0x41, bootBytes).ToArray());
			await stream.WriteAsync(ReadyMarker.AsMemory(0, 5));
			await stream.WriteAsync(ReadyMarker.AsMemory(5));
			Assert.Equal(new byte[5], await ReadBytes(stream, 5));
			Assert.Equal(0x323354494E554F4Dul, await ready.Task.WaitAsync(TimeSpan.FromSeconds(5)));

			await stream.WriteAsync(new byte[] { 7, 0, 0, 0, 42, 0, 0, 0, 0, 0, 0, 0 });
			Assert.Equal(42ul, await result.Task.WaitAsync(TimeSpan.FromSeconds(5)));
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
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		using var client = new TcpClient();
		await client.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
		using var peer = await listener.AcceptTcpClientAsync();
		var transport = new DebugServerEngine(synchronizeX86Startup: true);
		transport.SetDispatch((_, _, _) => { });
		transport.Stream = new DebugNetworkStream(client.Client, false);

		try
		{
			var stream = peer.GetStream();
			for (var attempt = 0; attempt < 3; attempt++)
			{
				await stream.WriteAsync(ReadyMarker);
				Assert.Equal(new byte[5], await ReadBytes(stream, 5));
			}

			transport.Send([new UnitTest(new UnitTestInfo(), new LinkerMethodInfo())
			{
				UnitTestID = 1,
				SerializedUnitTest = [0x11223344]
			}]);
			Assert.Equal(new byte[] { 1, 0, 0, 0, 4, 0x44, 0x33, 0x22, 0x11 }, await ReadBytes(stream, 9));
		}
		finally
		{
			transport.Disconnect();
		}
	}

	[Fact]
	public async Task X86ReconnectionResetsPartialMarkerAndReceiveDiagnostics()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		using var firstClient = new TcpClient();
		await firstClient.ConnectAsync(IPAddress.Loopback, port);
		using var firstPeer = await listener.AcceptTcpClientAsync();
		var transport = new DebugServerEngine(synchronizeX86Startup: true);
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		transport.SetDispatch((_, id, _) => { if (id == 0) ready.TrySetResult(); });
		transport.Stream = new DebugNetworkStream(firstClient.Client, false);

		try
		{
			await firstPeer.GetStream().WriteAsync(ReadyMarker.AsMemory(0, 5));
			firstPeer.Client.Shutdown(SocketShutdown.Send);
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
			while (transport.IsConnected)
				await Task.Delay(20, timeout.Token);

			Assert.False(ready.Task.IsCompleted);
			Assert.Contains("Received serial bytes: 5;", transport.ReceiveDiagnostics);
			Assert.Contains("Serial stream closed by the guest.", transport.ReceiveDiagnostics);
			transport.Disconnect();

			using var secondClient = new TcpClient();
			await secondClient.ConnectAsync(IPAddress.Loopback, port);
			using var secondPeer = await listener.AcceptTcpClientAsync();
			transport.Stream = new DebugNetworkStream(secondClient.Client, false);
			Assert.Equal("Received serial bytes: 0; receive error: none.", transport.ReceiveDiagnostics);
			await secondPeer.GetStream().WriteAsync(ReadyMarker);
			Assert.Equal(new byte[5], await ReadBytes(secondPeer.GetStream(), 5));
			await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal("Received serial bytes: 12; receive error: none.", transport.ReceiveDiagnostics);
		}
		finally
		{
			transport.Disconnect();
		}
	}

	private static async Task<byte[]> ReadBytes(Stream stream, int count)
	{
		var bytes = new byte[count];
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		await stream.ReadExactlyAsync(bytes, timeout.Token);
		return bytes;
	}
}
