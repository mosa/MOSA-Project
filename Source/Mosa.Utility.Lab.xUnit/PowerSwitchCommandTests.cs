// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Xunit;
using Xunit.Abstractions;
using Mosa.TestSupport;

namespace Mosa.Utility.Lab.xUnit;

public sealed class PowerSwitchCommandTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public PowerSwitchCommandTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine);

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
	public async Task WebhookDisposalCancelsIncompleteRequestAndReleasesPort()
	{
		var webhook = new Webhook(sockets);
		var endpoint = new IPEndPoint(IPAddress.Loopback, new Uri(webhook.Url).Port);
		using var client = new TcpClient();

		try
		{
			await sockets.ConnectAsync(client, endpoint);
			await sockets.RunAsync("partial webhook request", token => client.GetStream().WriteAsync("GET /incomplete"u8.ToArray(), token).AsTask());
			Assert.Empty(webhook.Requests);
		}
		finally
		{
			webhook.Dispose();
		}

		using var rebound = new TcpListener(endpoint);
		rebound.Start();
		Assert.Equal(endpoint, rebound.LocalEndpoint);
	}

	[Theory]
	[InlineData("ha-webhook", "address=localhost token-on=secret-on token-off=secret-off payload-name=bench")]
	[InlineData("generic-webhook", "url-on=http://localhost/on url-off=http://localhost/off")]
	[InlineData("shelly-gen1", "address=localhost relay=0")]
	[InlineData("shelly-gen2", "address=localhost relay=1")]
	[InlineData("tasmota", "address=localhost relay=1")]
	public async Task DefinitionsCanBeRegisteredAndShown(string kind, string fields)
	{
		using var fixture = new Fixture();
		using var client = fixture.Connect();
		Assert.Equal("OK power-switch=bench registered", (await client.Command($"register power-switch name=bench kind={kind} {fields}"))[^1]);
		var show = await client.Command("show power-switch name=bench");
		Assert.Contains(show, line => line.Contains("kind=" + kind));
		Assert.DoesNotContain(show, line => line.Contains("secret-on") || line.Contains("secret-off"));

		if (kind == "ha-webhook")
		{
			Assert.Contains(show, line => line.Contains("token-on=set"));
			Assert.Contains(show, line => line.Contains("token-off=set"));
		}
	}

	[Fact]
	public async Task ReplacementUpdateAndUnregisterPreserveOrRemoveMappings()
	{
		using var fixture = new Fixture();
		using var client = fixture.Connect();
		Assert.StartsWith("OK", (await client.Command("register power-switch name=bench kind=generic-webhook url-on=http://localhost/a url-off=http://localhost/b"))[^1]);
		var device = fixture.Device("first", "00-11-22-33-44-11", "bench");
		Assert.StartsWith("OK", (await client.Command("register power-switch name=bench kind=generic-webhook url-on=http://localhost/c url-off=http://localhost/d"))[^1]);
		Assert.Equal("bench", device.Config.PowerDevice);
		Assert.Contains(await client.Command("list power-switches"), line => line.Contains("switch=bench") && line.Contains("kind=generic-webhook") && line.Contains("devices=1"));
		Assert.Contains(await client.Command("show power-switch name=bench"), line => line.Contains("url-on=http://localhost/c"));
		Assert.StartsWith("OK", (await client.Command("register power-switch name=bench kind=generic-webhook url-on=http://localhost/ignored url-off=http://localhost/ignored if-missing=true"))[^1]);
		Assert.Contains(await client.Command("show power-switch name=bench"), line => line.Contains("url-on=http://localhost/c"));
		Assert.StartsWith("OK", (await client.Command("config power-switch name=bench url-on=http://localhost/e"))[^1]);
		Assert.StartsWith("ERR", (await client.Command("config power-switch name=bench relay=0"))[^1]);
		Assert.Contains(await client.Command("show power-switch name=bench"), line => line.Contains("url-on=http://localhost/e"));
		var removed = await client.Command("unregister power-switch name=bench");
		Assert.Contains("# device=first power-device=none", removed);
		Assert.Equal("OK power-switch=bench removed", removed[^1]);
		Assert.Null(device.Config.PowerDevice);
		Assert.DoesNotContain("power-device=", File.ReadAllText(device.DeviceFilePath));
		Assert.Equal("http://localhost/fallback", device.Config.PowerWebhookOn);
	}

	[Fact]
	public async Task ReplacementCanChangeKindButMappedDeviceCannotOperateUntilCorrected()
	{
		using var fixture = new Fixture();
		using var client = fixture.Connect();
		await client.Command("register power-switch name=bench kind=generic-webhook url-on=http://localhost/on url-off=http://localhost/off");
		var device = fixture.Device("first", "00-11-22-33-44-11", "bench");
		Assert.Equal("OK power-switch=bench registered", (await client.Command("register power-switch -override name=bench kind=shelly-gen1 address=localhost"))[^1]);
		Assert.Equal("bench", device.Config.PowerDevice);
		Assert.StartsWith("ERR bad-config", (await client.Command("power device=first on"))[^1]);
		Assert.StartsWith("OK", (await client.Command("config device=first power-device=none"))[^1]);
		Assert.Null(device.Config.PowerDevice);
		Assert.DoesNotContain("power-device=", File.ReadAllText(device.DeviceFilePath));
	}

	[Fact]
	public async Task RemovedMappingUsesDeviceFallback()
	{
		using var webhook = new Webhook(sockets);
		using var fixture = new Fixture();
		using var client = fixture.Connect();
		await client.Command($"register power-switch name=bench kind=generic-webhook url-on={webhook.Url}switch-on url-off={webhook.Url}switch-off");
		var device = fixture.Device("first", "00-11-22-33-44-11", "bench");
		device.ApplyConfig(device.Config with { PowerWebhookOn = webhook.Url + "fallback-on", PowerWebhookOff = webhook.Url + "fallback-off" });
		Assert.StartsWith("OK", (await client.Command("unregister power-switch name=bench"))[^1]);
		Assert.Equal("OK device=first power=on", (await client.Command("power device=first on"))[^1]);
		Assert.True(webhook.Requests.TryDequeue(out var path));
		Assert.Equal("/fallback-on", path);
	}

	[Fact]
	public async Task BulkMappingClearAndSwitchRemoval()
	{
		using var fixture = new Fixture();
		using var client = fixture.Connect();
		await client.Command("register power-switch name=one kind=generic-webhook url-on=http://localhost/on url-off=http://localhost/off");
		await client.Command("register power-switch name=two kind=generic-webhook url-on=http://localhost/on url-off=http://localhost/off");
		var first = fixture.Device("first", "00-11-22-33-44-11", "one");
		var second = fixture.Device("second", "00-11-22-33-44-22", "two");
		var clear = await client.Command("config device=all power-device=none");
		Assert.Equal("OK devices=2", clear[^1]);
		Assert.Null(first.Config.PowerDevice);
		Assert.Null(second.Config.PowerDevice);
		first.ApplyConfig(first.Config with { PowerDevice = "one" });
		second.ApplyConfig(second.Config with { PowerDevice = "two" });
		var remove = await client.Command("unregister power-switch all");
		Assert.Equal("OK switches=2", remove[^1]);
		Assert.Null(first.Config.PowerDevice);
		Assert.Null(second.Config.PowerDevice);
		Assert.DoesNotContain("power-device=", File.ReadAllText(first.DeviceFilePath));
		Assert.DoesNotContain("power-device=", File.ReadAllText(second.DeviceFilePath));
	}

	[Fact]
	public async Task DerivedMappingLocksDevicePowerButDirectPowerBypassesRuns()
	{
		using var webhook = new Webhook(sockets);
		using var fixture = new Fixture();
		using var client = fixture.Connect();
		Assert.StartsWith("OK", (await client.Command($"register power-switch name=bench kind=generic-webhook url-on={webhook.Url}on url-off={webhook.Url}off"))[^1]);
		var first = fixture.Device("first", "00-11-22-33-44-11", "bench");
		var second = fixture.Device("second", "00-11-22-33-44-22", "bench");
		var run = new Run { Device = second, Owner = client.Session };
		second.ActiveRun = run;

		try
		{
			Assert.StartsWith("ERR power-busy", (await client.Command("power device=first on"))[^1]);
			Assert.Contains(await client.Command("power switch=bench status"), line => line.Contains("power=unknown"));
			Assert.Equal("OK switch=bench power=on", (await client.Command("power switch=bench on"))[^1]);
			Assert.Contains(await client.Command("power switch=bench status"), line => line.Contains("power=on"));
			Assert.Equal("OK switch=bench power=off", (await client.Command("power switch=bench off"))[^1]);
			Assert.Same(run, second.ActiveRun);
			Assert.Null(first.LastPowerAction);
			Assert.Null(second.LastPowerAction);
			Assert.Equal(2, webhook.Requests.Count);
		}
		finally
		{
			second.ActiveRun = null;
		}
	}

	[Fact]
	public async Task DirectAllIncludesUnmappedSwitchesAndContinuesAfterFailure()
	{
		using var webhook = new Webhook(sockets);
		using var fixture = new Fixture();
		using var client = fixture.Connect();
		await client.Command("register power-switch name=a kind=generic-webhook url-on=http://127.0.0.1:1/on url-off=http://127.0.0.1:1/off");
		await client.Command($"register power-switch name=b kind=generic-webhook url-on={webhook.Url}on url-off={webhook.Url}off");
		var result = await client.Command("power switch=all on");
		Assert.Contains(result, line => line.StartsWith("# switch=a error="));
		Assert.Contains("# switch=b power=on", result);
		Assert.Equal("OK switches=2", result[^1]);
		Assert.Single(webhook.Requests);
		Assert.StartsWith("ERR unknown-switch", (await client.Command("power switch=missing on"))[^1]);
	}

	private sealed class Fixture : IDisposable
	{
		private readonly string home = Path.Combine(Path.GetTempPath(), "MosaSwitchCommands-" + Guid.NewGuid().ToString("N"));
		internal LabHost Host { get; }

		internal Fixture() => Host = LabHost.Start(new LabOptions(home, 0, null, null, true));

		internal Device Device(string name, string mac, string powerDevice) => Host.Devices.Register(new DeviceConfig
		{
			Name = name, Mac = mac, Kind = "physical", Platform = "x64", Power = "generic-webhook", PowerDevice = powerDevice,
			PowerWebhookOn = "http://localhost/fallback", PowerWebhookOff = "http://localhost/fallback",
		});

		internal Connection Connect() => new Connection(Host);

		public void Dispose()
		{
			Host.Dispose();
			Directory.Delete(home, true);
		}
	}

	private sealed class Connection : IDisposable
	{
		private readonly Stream stream;
		private readonly StreamReader reader;
		private readonly StreamWriter writer;
		internal Session Session { get; }

		internal Connection(LabHost host)
		{
			stream = host.CreateLocalSession(out var session);
			Session = session;
			reader = new StreamReader(stream, leaveOpen: true);
			writer = new StreamWriter(stream, leaveOpen: true) { AutoFlush = true };
			Assert.StartsWith("* lab ready", reader.ReadLine());
		}

		internal async Task<string[]> Command(string command)
		{
			await writer.WriteLineAsync(command);
			var result = new List<string>();

			while (true)
			{
				var line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
				Assert.NotNull(line);

				if (line.StartsWith("*"))
					continue;

				result.Add(line);

				if (line.StartsWith("OK") || line.StartsWith("ERR"))
					return result.ToArray();
			}
		}

		public void Dispose()
		{
			writer.Dispose();
			reader.Dispose();
			stream.Dispose();
		}
	}

	private sealed class Webhook : IDisposable
	{
		private readonly SocketTestSession sockets;
		private readonly TcpListener listener = new(IPAddress.Loopback, 0);
		private readonly CancellationTokenSource shutdown = new();
		private readonly Task pump;

		internal string Url { get; }
		internal ConcurrentQueue<string> Requests { get; } = new ConcurrentQueue<string>();

		internal Webhook(SocketTestSession sockets)
		{
			this.sockets = sockets;
			listener.Start();
			Url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
			pump = Pump();
			sockets.Log($"[Test] Webhook listening on {Url}.");
		}

		private async Task Pump()
		{
			try
			{
				await sockets.RunAsync("webhook requests", async deadline =>
				{
					using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(deadline, shutdown.Token);
					var token = cancellation.Token;

					while (true)
					{
						using var client = await listener.AcceptTcpClientAsync(token);
						using var stream = client.GetStream();
						using var reader = new StreamReader(stream, leaveOpen: true);
						var request = await reader.ReadLineAsync(token);
						Assert.NotNull(request);
						var fields = request.Split(' ');
						Assert.Equal(3, fields.Length);

						while (true)
						{
							var header = await reader.ReadLineAsync(token);
							Assert.NotNull(header);

							if (header.Length == 0)
								break;
						}

						Requests.Enqueue(new Uri(new Uri(Url), fields[1]).AbsolutePath);
						await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), token);
					}
				});
			}
			catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
			{
			}
		}

		public void Dispose()
		{
			shutdown.Cancel();

			try
			{
				sockets.RunAsync("webhook pump stop", token => pump.WaitAsync(token)).GetAwaiter().GetResult();
			}
			finally
			{
				listener.Stop();
				shutdown.Dispose();
			}
		}
	}
}
