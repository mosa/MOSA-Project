// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class PowerDriverFallbackTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public PowerDriverFallbackTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine);

	public void Dispose() => sockets.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public void WebhookCanBeDisposedImmediatelyAfterStartup()
	{
		for (var attempt = 0; attempt < 10; attempt++)
		{
			using var webhook = new Webhook(sockets);
			Assert.Empty(webhook.Requests);
		}
	}

	[Fact]
	public async Task WebhookDisposalCancelsAnIncompleteRequest()
	{
		using var webhook = new Webhook(sockets);
		using var client = new TcpClient();
		var uri = new Uri(webhook.Url);
		await client.ConnectAsync(IPAddress.Loopback, uri.Port);
		var request = Encoding.ASCII.GetBytes($"POST /power/on HTTP/1.1\r\nHost: {uri.Authority}\r\nContent-Length: 100\r\n\r\n");
		await client.GetStream().WriteAsync(request);
		await webhook.RequestStarted.WaitAsync(TimeSpan.FromSeconds(5));

		webhook.Dispose();
		Assert.True(webhook.Completion.IsCompletedSuccessfully);
	}

	[Fact]
	public void UnmappedDeviceUsesDeviceConfigurationAndLegacySharing()
	{
		using var webhook = new Webhook(sockets);
		using var fixture = new Fixture();
		var first = fixture.Device("first", "00-11-22-33-44-77", "legacy switch", webhook.Url, true);
		var second = fixture.Device("second", "00-11-22-33-44-88", "legacy switch", webhook.Url);
		using var connection = fixture.Host.CreateLocalSession(out var session);

		second.ActiveRun = new Run { Device = second, Owner = session };
		Assert.Equal("power-busy", Assert.Throws<LabException>(() => PowerDriver.Off(fixture.Host, first)).Code);
		Assert.Empty(webhook.Requests);
		second.ActiveRun = null;
		PowerDriver.On(fixture.Host, first);
		AssertPayload(webhook, "on", "legacy switch");
		first.LastPowerAction = null;
	}

	[Fact]
	public void PlugUsesDirectionalHooksAndNameOnlyPayload()
	{
		using var webhook = new Webhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Host.Devices.Register(new DeviceConfig
		{
			Name = "plug", Mac = "00-11-22-33-44-55", Kind = "physical", Power = "plug",
			PowerDevice = "plug switch", PowerWebhookOn = webhook.Url + "on", PowerWebhookOff = webhook.Url + "off",
		});

		PowerDriver.On(fixture.Host, device);
		AssertPayload(webhook, "on", "plug switch");
		PowerDriver.Off(fixture.Host, device);
		AssertPayload(webhook, "off", "plug switch");
		Assert.Empty(webhook.Requests);
	}

	[Fact]
	public void FailedCycleOnLeavesLastActionOff()
	{
		using var webhook = new Webhook(sockets, failOn: true);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-55", "fallback switch", webhook.Url);

		var exception = Assert.Throws<LabException>(() => PowerDriver.Cycle(fixture.Host, device));
		Assert.Equal("internal", exception.Code);
		Assert.Contains("HTTP 500", exception.Message);
		AssertPayload(webhook, "off", "fallback switch");
		AssertPayload(webhook, "on", "fallback switch");
		Assert.Equal("off", device.LastPowerAction);
		Assert.Empty(webhook.Requests);
	}

	private static void AssertPayload(Webhook webhook, string action, string name)
	{
		Assert.True(webhook.Requests.TryDequeue(out var request));
		Assert.Equal("POST", request.Method);
		Assert.Equal("/power/" + action, request.Path);
		using var json = JsonDocument.Parse(request.Body);
		var property = Assert.Single(json.RootElement.EnumerateObject());
		Assert.Equal("device", property.Name);
		Assert.Equal(name, property.Value.GetString());
	}

	private sealed class Fixture : IDisposable
	{
		private readonly string home = Path.Combine(Path.GetTempPath(), "MosaLabPower-" + Guid.NewGuid().ToString("N"));
		internal LabHost Host { get; }

		internal Fixture() => Host = LabHost.Start(new LabOptions(home, 0, null, null, true));

		internal Device Device(string name, string mac, string powerDevice, string url, bool shared = false)
			=> Host.Devices.Register(new DeviceConfig
			{
				Name = name, Mac = mac, Kind = "physical", Platform = "x64", Power = "generic-webhook",
				PowerDevice = powerDevice, PowerWebhookOn = url + "on", PowerWebhookOff = url + "off", PowerShared = shared,
			});

		public void Dispose()
		{
			Host.Dispose();
			Directory.Delete(home, true);
		}
	}

	private sealed class Webhook : IDisposable
	{
		private readonly HttpListener listener;
		private readonly Task pump;
		private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
		private readonly TaskCompletionSource requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		private bool disposed;

		internal string Url { get; }
		internal Task RequestStarted => requestStarted.Task;
		internal Task Completion => pump;
		internal ConcurrentQueue<(string Method, string Path, string Body)> Requests { get; } = new ConcurrentQueue<(string Method, string Path, string Body)>();

		internal Webhook(SocketTestSession sockets, bool failOn = false)
		{
			for (var attempt = 0; ; attempt++)
			{
				var port = new TcpListener(IPAddress.Loopback, 0);
				port.Start();
				var url = $"http://127.0.0.1:{((IPEndPoint)port.LocalEndpoint).Port}/power/";
				port.Stop();
				var candidate = new HttpListener();

				try
				{
					candidate.Prefixes.Add(url);
					candidate.Start();
					listener = candidate;
					Url = url;
					break;
				}
				catch (HttpListenerException exception) when (attempt < 4 && exception.ErrorCode is 32 or 48 or 98 or 183 or 10048)
				{
					candidate.Close();
				}
				catch
				{
					candidate.Close();
					throw;
				}
			}

			pump = PumpAsync(failOn);
			sockets.Log($"[Test] Webhook listening on {Url}.");
		}

		private async Task PumpAsync(bool failOn)
		{
			try
			{
				while (true)
				{
					var context = await listener.GetContextAsync().WaitAsync(shutdown.Token).ConfigureAwait(false);
					using var registration = shutdown.Token.Register(context.Response.Abort);
					using var reader = new StreamReader(context.Request.InputStream);
					requestStarted.TrySetResult();
					Requests.Enqueue((context.Request.HttpMethod, context.Request.Url.AbsolutePath, await reader.ReadToEndAsync(shutdown.Token).ConfigureAwait(false)));

					if (failOn && context.Request.Url.AbsolutePath == "/power/on")
						context.Response.StatusCode = 500;

					context.Response.Close();
				}
			}
			catch (Exception exception) when (shutdown.IsCancellationRequested
				&& exception is HttpListenerException or ObjectDisposedException or InvalidOperationException or OperationCanceledException or IOException)
			{
			}
		}

		public void Dispose()
		{
			if (disposed)
				return;

			disposed = true;
			shutdown.Cancel();
			listener.Close();

			try
			{
				pump.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
			}
			finally
			{
				shutdown.Dispose();
			}
		}
	}
}
