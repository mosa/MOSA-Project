// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using System.Text.Json;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class QmpClientTests
{
	[Fact]
	public async Task ConnectionIsReadyOnlyAfterCapabilityHandshake()
	{
		using var qmp = new QmpClient();
		var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(10));
		using var peer = new TcpClient();
		await peer.ConnectAsync("127.0.0.1", qmp.Port);
		using var reader = new StreamReader(peer.GetStream());
		using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };

		Assert.False(qmp.Connected);
		await writer.WriteLineAsync("{\"QMP\":{}}");
		var capabilities = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
		using var request = JsonDocument.Parse(capabilities);
		Assert.Equal("qmp_capabilities", request.RootElement.GetProperty("execute").GetString());
		var id = request.RootElement.GetProperty("id").GetInt32();

		Assert.False(qmp.Connected);
		Assert.Throws<IOException>(() => qmp.SystemReset());
		await writer.WriteLineAsync($"{{\"return\":{{}},\"id\":{id}}}");
		await accept.WaitAsync(TimeSpan.FromSeconds(5));
		Assert.True(qmp.Connected);

		var reset = Task.Run(qmp.SystemReset);
		var resetLine = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
		using var resetRequest = JsonDocument.Parse(resetLine);
		Assert.Equal("system_reset", resetRequest.RootElement.GetProperty("execute").GetString());
		var resetId = resetRequest.RootElement.GetProperty("id").GetInt32();
		await writer.WriteLineAsync($"{{\"return\":{{}},\"id\":{resetId}}}");
		await reset.WaitAsync(TimeSpan.FromSeconds(5));
	}

	[Fact]
	public async Task RejectedCapabilitiesNeverMarkConnectionReady()
	{
		using var qmp = new QmpClient();
		var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(10));
		using var peer = new TcpClient();
		await peer.ConnectAsync("127.0.0.1", qmp.Port);
		using var reader = new StreamReader(peer.GetStream());
		using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };
		await writer.WriteLineAsync("{\"QMP\":{}}");
		var capabilities = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
		using var request = JsonDocument.Parse(capabilities);
		var id = request.RootElement.GetProperty("id").GetInt32();

		await writer.WriteLineAsync($"{{\"error\":{{\"class\":\"GenericError\",\"desc\":\"rejected\"}},\"id\":{id}}}");
		var exception = await Assert.ThrowsAsync<IOException>(() => accept.WaitAsync(TimeSpan.FromSeconds(5)));
		Assert.Contains("qmp_capabilities", exception.Message);
		Assert.False(qmp.Connected);
		Assert.Throws<IOException>(() => qmp.SystemReset());
	}

	[Fact]
	public async Task MultipleIdleMonitorsCanNegotiateAndReplyConcurrently()
	{
		await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ =>
		{
			using var qmp = new QmpClient();
			var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(5));
			using var peer = new TcpClient();
			await peer.ConnectAsync("127.0.0.1", qmp.Port);
			using var reader = new StreamReader(peer.GetStream());
			using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };
			await writer.WriteLineAsync("{\"QMP\":{}}");
			using var capabilities = JsonDocument.Parse(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			var id = capabilities.RootElement.GetProperty("id").GetInt32();
			await writer.WriteLineAsync($"{{\"return\":{{}},\"id\":{id}}}");
			await accept.WaitAsync(TimeSpan.FromSeconds(5));

			var status = qmp.ExecuteAsync("query-status");
			using var request = JsonDocument.Parse(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.Equal("query-status", request.RootElement.GetProperty("execute").GetString());
			var statusId = request.RootElement.GetProperty("id").GetInt32();
			await writer.WriteLineAsync($"{{\"return\":\"running\",\"id\":{statusId}}}");
			Assert.Equal("running", await status.WaitAsync(TimeSpan.FromSeconds(5)));
		})).WaitAsync(TimeSpan.FromSeconds(10));
	}

	[Fact]
	public async Task CapabilityNegotiationHonorsTheConnectionTimeout()
	{
		using var qmp = new QmpClient();
		var accept = qmp.AcceptAsync(TimeSpan.FromSeconds(1));
		using var peer = new TcpClient();
		await peer.ConnectAsync("127.0.0.1", qmp.Port);
		using var reader = new StreamReader(peer.GetStream());
		using var writer = new StreamWriter(peer.GetStream()) { AutoFlush = true };
		await writer.WriteLineAsync("{\"QMP\":{}}");
		Assert.NotNull(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => accept.WaitAsync(TimeSpan.FromSeconds(5)));
		Assert.False(qmp.Connected);
	}
}
