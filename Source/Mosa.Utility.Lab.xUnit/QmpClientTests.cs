// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using System.Text.Json;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class QmpClientTests : IDisposable
{
	private readonly SocketTestSession session;

	public QmpClientTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public async Task ConnectionIsReadyOnlyAfterCapabilityHandshake()
	{
		using var qmp = new QmpClient();
		var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(10));
		using var peer = new TcpClient();
		await session.ConnectLabAsync(peer, qmp.Port);
		using var reader = new StreamReader(peer.GetStream());
		using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };

		Assert.False(qmp.Connected);
		await session.WriteLineAsync(writer, "{\"QMP\":{}}");
		var capabilities = await session.ReadLineAsync(reader);
		using var request = JsonDocument.Parse(capabilities);
		Assert.Equal("qmp_capabilities", request.RootElement.GetProperty("execute").GetString());
		var id = request.RootElement.GetProperty("id").GetInt32();

		Assert.False(qmp.Connected);
		Assert.Throws<IOException>(() => qmp.SystemReset());
		await session.WriteLineAsync(writer, $"{{\"return\":{{}},\"id\":{id}}}");
		await session.RunAsync("accept completion", token => accept.WaitAsync(token));
		Assert.True(qmp.Connected);

		var reset = Task.Run(qmp.SystemReset);
		var resetLine = await session.ReadLineAsync(reader);
		using var resetRequest = JsonDocument.Parse(resetLine);
		Assert.Equal("system_reset", resetRequest.RootElement.GetProperty("execute").GetString());
		var resetId = resetRequest.RootElement.GetProperty("id").GetInt32();
		await session.WriteLineAsync(writer, $"{{\"return\":{{}},\"id\":{resetId}}}");
		await session.RunAsync("reset completion", token => reset.WaitAsync(token));
	}

	[Fact]
	public async Task RejectedCapabilitiesNeverMarkConnectionReady()
	{
		using var qmp = new QmpClient();
		var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(10));
		using var peer = new TcpClient();
		await session.ConnectLabAsync(peer, qmp.Port);
		using var reader = new StreamReader(peer.GetStream());
		using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };
		await session.WriteLineAsync(writer, "{\"QMP\":{}}");
		var capabilities = await session.ReadLineAsync(reader);
		using var request = JsonDocument.Parse(capabilities);
		var id = request.RootElement.GetProperty("id").GetInt32();

		await session.WriteLineAsync(writer, $"{{\"error\":{{\"class\":\"GenericError\",\"desc\":\"rejected\"}},\"id\":{id}}}");
		var exception = await Assert.ThrowsAsync<IOException>(() => session.RunAsync("capability rejection", token => accept.WaitAsync(token)));
		Assert.Contains("qmp_capabilities", exception.Message);
		Assert.False(qmp.Connected);
		Assert.Throws<IOException>(() => qmp.SystemReset());
	}

	[Fact]
	public async Task MultipleIdleMonitorsCanNegotiateAndReplyConcurrently()
	{
		var monitors = Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
		{
			using var qmp = new QmpClient();
			var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(5));
			using var peer = new TcpClient();
			await session.ConnectLabAsync(peer, qmp.Port);
			using var reader = new StreamReader(peer.GetStream());
			using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };
			await session.WriteLineAsync(writer, "{\"QMP\":{}}");
			using var capabilities = JsonDocument.Parse(await session.ReadLineAsync(reader));
			var id = capabilities.RootElement.GetProperty("id").GetInt32();
			await session.WriteLineAsync(writer, $"{{\"return\":{{}},\"id\":{id}}}");
			await session.RunAsync("accept completion", token => accept.WaitAsync(token));

			var status = qmp.ExecuteAsync("query-status");
			using var request = JsonDocument.Parse(await session.ReadLineAsync(reader));
			Assert.Equal("query-status", request.RootElement.GetProperty("execute").GetString());
			var statusId = request.RootElement.GetProperty("id").GetInt32();
			await session.WriteLineAsync(writer, $"{{\"return\":\"running\",\"id\":{statusId}}}");
			Assert.Equal("running", await session.RunAsync("status completion", token => status.WaitAsync(token)));
		}));
		await session.RunAsync("concurrent monitors", token => monitors.WaitAsync(token));
	}

	[Fact]
	public async Task CapabilityNegotiationHonorsTheConnectionTimeout()
	{
		using var qmp = new QmpClient();
		var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(1));
		using var peer = new TcpClient();
		await session.ConnectLabAsync(peer, qmp.Port);
		using var reader = new StreamReader(peer.GetStream());
		using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };
		await session.WriteLineAsync(writer, "{\"QMP\":{}}");
		Assert.NotNull(await session.ReadLineAsync(reader));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.RunAsync("capability timeout", token => accept.WaitAsync(token)));
		Assert.False(qmp.Connected);
	}
}
