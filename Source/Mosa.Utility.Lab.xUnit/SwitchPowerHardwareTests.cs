// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;
using Mosa.TestSupport;

namespace Mosa.Utility.Lab.xUnit;

public sealed class SwitchPowerHardwareTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public SwitchPowerHardwareTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine, TimeSpan.FromSeconds(60));

	public void Dispose() => sockets.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ServerCanBeDisposedImmediatelyAfterStartup(bool cancelTest)
	{
		using var cancellation = new CancellationTokenSource();
		await using var session = new SocketTestSession(cancellation: cancellation.Token);
		var server = new SwitchServer(session);
		Assert.StartsWith("http://127.0.0.1:", server.Url);

		if (cancelTest)
			cancellation.Cancel();

		server.Dispose();
		Assert.True(server.Completion.IsCompletedSuccessfully);
	}

	[Fact]
	public void HomeAssistantConstructsDirectionalUrls()
	{
		var powerSwitch = new PowerSwitch("ha-webhook", null, null, "bench", "home.example", "on token", "off-token");

		Assert.Equal("http://home.example:8123/api/webhook/on%20token", SwitchPowerHardware.HaUrl(powerSwitch, true));
		Assert.Equal("http://home.example:8123/api/webhook/off-token", SwitchPowerHardware.HaUrl(powerSwitch, false));
	}

	[Fact]
	public void GenericWebhookUsesStoredUrlsAndNameOnlyPayload()
	{
		using var server = new SwitchServer(sockets);
		var powerSwitch = new PowerSwitch("generic-webhook", server.Url + "custom/on?token=1", server.Url + "other/off", "bench");

		SwitchPowerHardware.Set(powerSwitch, true);
		SwitchPowerHardware.Set(powerSwitch, false);
		var on = server.Next();
		var off = server.Next();
		Assert.Equal(("POST", "/custom/on?token=1"), (on.Method, on.Target));
		Assert.Equal(("POST", "/other/off"), (off.Method, off.Target));
		Assert.Equal("{\"device\":\"bench\"}", on.Body);
		Assert.Equal(on.Body, off.Body);
	}

	[Fact]
	public void ShellyGen2SetsAndReadsStatus()
	{
		using var server = new SwitchServer(sockets);
		var powerSwitch = new PowerSwitch("shelly-gen2", null, null, "bench", server.Address, Relay: 2);

		SwitchPowerHardware.Set(powerSwitch, true);
		SwitchPowerHardware.Set(powerSwitch, false);
		var status = SwitchPowerHardware.GetStatus(powerSwitch);
		Assert.False(status.On);
		Assert.Equal(12.5, status.Watts);
		AssertRpc(server.Next(), "Switch.Set", 2, true);
		AssertRpc(server.Next(), "Switch.Set", 2, false);
		AssertRpc(server.Next(), "Switch.GetStatus", 2, null);
	}

	[Fact]
	public void ShellyGen1UsesRelayAndReadsStateAndPower()
	{
		using var server = new SwitchServer(sockets);
		var powerSwitch = new PowerSwitch("shelly-gen1", null, null, "bench", server.Address, Relay: 1);

		SwitchPowerHardware.Set(powerSwitch, true);
		SwitchPowerHardware.Set(powerSwitch, false);
		var status = SwitchPowerHardware.GetStatus(powerSwitch);
		Assert.False(status.On);
		Assert.Equal(8.5, status.Watts);
		Assert.Equal(("GET", "/relay/1?turn=on"), server.Next().Pair);
		Assert.Equal(("GET", "/relay/1?turn=off"), server.Next().Pair);
		Assert.Equal(("GET", "/status"), server.Next().Pair);
	}

	[Theory]
	[InlineData("shelly-gen1")]
	[InlineData("shelly-gen2")]
	public void ShellyDefaultsToRelayZero(string kind)
	{
		using var server = new SwitchServer(sockets);
		var powerSwitch = new PowerSwitch(kind, null, null, "bench", server.Address);
		SwitchPowerHardware.Set(powerSwitch, true);
		var request = server.Next();

		if (kind == "shelly-gen1")
			Assert.Equal(("GET", "/relay/0?turn=on"), request.Pair);
		else
			AssertRpc(request, "Switch.Set", 0, true);
	}

	[Theory]
	[InlineData(null, 1)]
	[InlineData(2, 2)]
	public void TasmotaUsesOneBasedRelayAndReadsStatus(int? relay, int expected)
	{
		using var server = new SwitchServer(sockets);
		var powerSwitch = new PowerSwitch("tasmota", null, null, "bench", server.Address, Relay: relay);

		SwitchPowerHardware.Set(powerSwitch, true);
		SwitchPowerHardware.Set(powerSwitch, false);
		var status = SwitchPowerHardware.GetStatus(powerSwitch);
		Assert.False(status.On);
		Assert.Equal(42, status.Watts);
		Assert.Equal($"/cm?cmnd=Power{expected}%20ON", server.Next().Target);
		Assert.Equal($"/cm?cmnd=Power{expected}%20OFF", server.Next().Target);
		Assert.Equal("/cm?cmnd=Status%2011", server.Next().Target);
		Assert.Equal("/cm?cmnd=Status%208", server.Next().Target);
	}

	[Theory]
	[InlineData("shelly-gen1")]
	[InlineData("shelly-gen2")]
	[InlineData("tasmota")]
	public void HardwareCycleSendsOffThenOn(string kind)
	{
		using var server = new SwitchServer(sockets);
		var home = Path.Combine(Path.GetTempPath(), "MosaLabCycle-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var device = host.Devices.Register(new DeviceConfig
			{
				Name = "bench", Mac = "00-11-22-33-44-55", Kind = "physical", Power = kind, PowerAddress = server.Address,
			});
			PowerDriver.Cycle(host, device);
			var off = server.Next();

			if (kind == "shelly-gen2")
			{
				AssertRpc(off, "Switch.Set", 0, false);
				AssertRpc(server.Next(), "Switch.GetStatus", 0, null);
			}
			else if (kind == "shelly-gen1")
			{
				Assert.Equal("/relay/0?turn=off", off.Target);
				Assert.Equal("/status", server.Next().Target);
			}
			else
			{
				Assert.Equal("/cm?cmnd=Power1%20OFF", off.Target);
				Assert.Equal("/cm?cmnd=Status%2011", server.Next().Target);
				Assert.Equal("/cm?cmnd=Status%208", server.Next().Target);
			}

			var on = server.Next();

			if (kind == "shelly-gen2")
			{
				AssertRpc(on, "Switch.Set", 0, true);
				AssertRpc(server.Next(), "Switch.GetStatus", 0, null);
			}
			else if (kind == "shelly-gen1")
			{
				Assert.Equal("/relay/0?turn=on", on.Target);
				Assert.Equal("/status", server.Next().Target);
			}
			else
			{
				Assert.Equal("/cm?cmnd=Power1%20ON", on.Target);
				Assert.Equal("/cm?cmnd=Status%2011", server.Next().Target);
				Assert.Equal("/cm?cmnd=Status%208", server.Next().Target);
			}

			device.LastPowerAction = null;
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task PowerStages_ReportAcceptanceConfirmationAndLiveFields()
	{
		using var server = new SwitchServer(sockets, holdStatus: true);
		var home = Path.Combine(Path.GetTempPath(), "MosaLabPowerStages-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var device = host.Devices.Register(new DeviceConfig
			{
				Name = "bench", Mac = "00-11-22-33-44-55", Kind = "physical", Power = "shelly-gen2", PowerAddress = server.Address,
			});
			Directory.CreateDirectory(device.ImageFolder);
			const string imageName = "nova-x64-Default.img";
			File.WriteAllBytes(Path.Combine(device.ImageFolder, imageName), new byte[512]);
			new ImageManifest("Nova", "x64", "Raw", "Default", "image", imageName, Array.Empty<ImageManifest.FileEntry>())
				.Save(Path.Combine(device.ImageFolder, ImageManifest.FileName));

			using var client = new TcpClient();
			await sockets.ConnectLabAsync(client, host.BoundPort);
			using var reader = new StreamReader(client.GetStream());
			using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			Assert.StartsWith("* lab ready", await sockets.ReadLineAsync(reader));

			async Task<string> Until(Func<string, bool> predicate)
			{
				while (true)
				{
					var line = await sockets.ReadLineAsync(reader);
					Assert.NotNull(line);

					if (predicate(line))
						return line;
				}
			}

			async Task<string[]> Command(string command)
			{
				await sockets.WriteLineAsync(writer, command);
				var lines = new List<string>();

				while (true)
				{
					var line = await sockets.ReadLineAsync(reader);
					Assert.NotNull(line);

					if (line.StartsWith("* ", StringComparison.Ordinal))
						continue;

					lines.Add(line);

					if (line.StartsWith("OK", StringComparison.Ordinal) || line.StartsWith("ERR", StringComparison.Ordinal))
						return lines.ToArray();
				}
			}

			Assert.Equal("OK selected=bench", (await Command("select bench"))[^1]);
			await sockets.WriteLineAsync(writer, "power on");
			Assert.Equal("* device=bench power=starting method=shelly-gen2", await Until(line => line.Contains("power=starting", StringComparison.Ordinal)));
			await server.StatusRequestStarted.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal("starting", device.PowerStage);
			var since = Assert.IsType<DateTimeOffset>(device.PowerSince);
			server.ReleaseStatus();
			Assert.Equal("* device=bench power=on method=shelly-gen2", await Until(line => line.Contains("power=on", StringComparison.Ordinal)));
			Assert.Equal("OK device=bench power=on", await sockets.ReadLineAsync(reader));

			var status = await Command("status");
			Assert.Contains(status, line => line == $"# device=bench state=leased power=on power-since={since:O}");
			var powerStatus = await Command("power status");
			Assert.Contains(powerStatus, line => line.StartsWith($"# device=bench power=on source=shelly-gen2 power-since={since:O}", StringComparison.Ordinal));
			var devices = await Command("list devices");
			Assert.Contains(devices, line => line.Contains($"image={imageName} power-stage=on power-since={since:O}", StringComparison.Ordinal));
			var show = await Command("show device=bench");
			Assert.Contains(show, line => line == $"# device=bench image={imageName}");
			Assert.Contains(show, line => line == "# device=bench power-stage=on");
			Assert.Contains(show, line => line == $"# device=bench power-since={since:O}");

			await sockets.WriteLineAsync(writer, "power off");
			Assert.Contains("power=stopping", await Until(line => line.Contains("power=stopping", StringComparison.Ordinal)));
			Assert.Contains("power=off", await Until(line => line.Contains("power=off", StringComparison.Ordinal)));
			Assert.Equal("OK device=bench power=off", await sockets.ReadLineAsync(reader));
			Assert.Equal("off", device.PowerStage);
			Assert.Null(device.PowerSince);

			var offStatus = await Command("status");
			Assert.Contains(offStatus, line => line == "# device=bench state=leased power=off");
			var offDevices = await Command("list devices");
			Assert.DoesNotContain(offDevices, line => line.Contains("power-stage=", StringComparison.Ordinal));
			Assert.DoesNotContain(offDevices, line => line.Contains("power-since=", StringComparison.Ordinal));
			var offShow = await Command("show device=bench");
			Assert.DoesNotContain(offShow, line => line.Contains("power-stage=", StringComparison.Ordinal));
			Assert.DoesNotContain(offShow, line => line.Contains("power-since=", StringComparison.Ordinal));
		}
		finally
		{
			server.ReleaseStatus();
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task FailedSwitchReadbackReturnsStageToOffAndCompletesEventWithError()
	{
		using var server = new SwitchServer(sockets, reportedStatus: false);
		var home = Path.Combine(Path.GetTempPath(), "MosaLabPowerFailure-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var device = host.Devices.Register(new DeviceConfig
			{
				Name = "bench", Mac = "00-11-22-33-44-55", Kind = "physical", Power = "shelly-gen2", PowerAddress = server.Address,
			});
			using var client = new TcpClient();
			await sockets.ConnectLabAsync(client, host.BoundPort);
			using var reader = new StreamReader(client.GetStream());
			using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			Assert.StartsWith("* lab ready", await sockets.ReadLineAsync(reader));
			await sockets.WriteLineAsync(writer, "select bench");
			Assert.Equal("OK selected=bench", await sockets.ReadLineAsync(reader));
			await sockets.WriteLineAsync(writer, "power on");

			async Task<string> Until(string marker)
			{
				while (true)
				{
					var line = await sockets.ReadLineAsync(reader);
					Assert.NotNull(line);

					if (line.Contains(marker, StringComparison.Ordinal))
						return line;
				}
			}

			Assert.Contains("power=starting", await Until("power=starting"));
			Assert.Contains("power=off method=shelly-gen2 error=internal", await Until("power=off method=shelly-gen2"));
			Assert.StartsWith("ERR internal", await sockets.ReadLineAsync(reader));
			Assert.Equal("off", device.PowerStage);
			Assert.Null(device.PowerSince);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task PowerStatusReportsTrackedStageWithoutProbingHardware()
	{
		using var server = new SwitchServer(sockets);
		var home = Path.Combine(Path.GetTempPath(), "MosaLabStatus-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			host.Devices.Register(new DeviceConfig
			{
				Name = "bench", Mac = "00-11-22-33-44-55", Kind = "physical", Power = "shelly-gen2", PowerAddress = server.Address,
			});
			using var client = new TcpClient();
			await sockets.ConnectLabAsync(client, host.BoundPort);
			using var reader = new StreamReader(client.GetStream());
			using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			Assert.StartsWith("* lab ready", await sockets.ReadLineAsync(reader));
			await sockets.WriteLineAsync(writer, "power status device=bench");
			Assert.Equal("# device=bench power=off source=shelly-gen2", await sockets.ReadLineAsync(reader));
			Assert.Equal("OK device=bench power=off", await sockets.ReadLineAsync(reader));
			Assert.False(server.HasRequests);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	private static void AssertRpc(Request request, string method, int relay, bool? on)
	{
		Assert.Equal(("POST", "/rpc"), request.Pair);
		using var json = JsonDocument.Parse(request.Body);
		Assert.Equal(method, json.RootElement.GetProperty("method").GetString());
		var parameters = json.RootElement.GetProperty("params");
		Assert.Equal(relay, parameters.GetProperty("id").GetInt32());

		if (on.HasValue)
			Assert.Equal(on.Value, parameters.GetProperty("on").GetBoolean());
		else
			Assert.False(parameters.TryGetProperty("on", out _));
	}

	private sealed record Request(string Method, string Target, string Body)
	{
		internal (string, string) Pair => (Method, Target);
	}

	private sealed class SwitchServer : IDisposable
	{
		private readonly HttpListener listener;
		private readonly Task pump;
		private readonly CancellationTokenSource shutdown = new();
		private readonly ConcurrentQueue<Request> requests = new ConcurrentQueue<Request>();
		private readonly bool? reportedStatus;
		private readonly bool holdStatus;
		private bool stateOn;
		private readonly TaskCompletionSource statusRequestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource statusRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		private volatile bool stopping;
		internal string Address { get; }
		internal string Url => "http://" + Address + "/";
		internal bool HasRequests => !requests.IsEmpty;
		internal Task StatusRequestStarted => statusRequestStarted.Task;
		internal Task Completion => pump;

		internal SwitchServer(SocketTestSession sockets, bool? reportedStatus = null, bool holdStatus = false)
		{
			this.reportedStatus = reportedStatus;
			this.holdStatus = holdStatus;

			// Another test can take the probed port before the listener does.
			for (var attempt = 0; listener == null; attempt++)
			{
				var port = new TcpListener(IPAddress.Loopback, 0);
				port.Start();
				Address = $"127.0.0.1:{((IPEndPoint)port.LocalEndpoint).Port}";
				port.Stop();
				var candidate = new HttpListener();
				candidate.Prefixes.Add(Url);
				try
				{
					candidate.Start();
					listener = candidate;
				}
				catch (HttpListenerException) when (attempt < 4)
				{
					candidate.Close();
				}
			}

			pump = PumpAsync();

			sockets.Log($"[Test] Power switch server listening on {Address}.");
		}

		private async Task PumpAsync()
		{
			try
			{
				while (true)
				{
					var context = await listener.GetContextAsync().WaitAsync(shutdown.Token).ConfigureAwait(false);
					using var registration = shutdown.Token.Register(context.Response.Abort);
					using var reader = new StreamReader(context.Request.InputStream);
					var body = await reader.ReadToEndAsync(shutdown.Token).ConfigureAwait(false);
					var target = context.Request.RawUrl;
					requests.Enqueue(new Request(context.Request.HttpMethod, target, body));
					string response;

					if (target == "/rpc" && body.Contains("Switch.Set", StringComparison.Ordinal))
					{
						using var json = JsonDocument.Parse(body);
						stateOn = json.RootElement.GetProperty("params").GetProperty("on").GetBoolean();
						response = "{\"result\":{}}";
					}
					else if (target.StartsWith("/relay/", StringComparison.Ordinal))
					{
						stateOn = target.EndsWith("turn=on", StringComparison.Ordinal);
						response = "{}";
					}
					else if (target.StartsWith("/cm?cmnd=Power", StringComparison.Ordinal))
					{
						stateOn = target.EndsWith("%20ON", StringComparison.Ordinal);
						response = "{}";
					}
					else if (target == "/rpc" && body.Contains("Switch.GetStatus", StringComparison.Ordinal))
					{
						statusRequestStarted.TrySetResult();

						if (holdStatus)
							await statusRelease.Task.WaitAsync(shutdown.Token).ConfigureAwait(false);

						response = $"{{\"result\":{{\"output\":{(reportedStatus ?? stateOn).ToString().ToLowerInvariant()},\"apower\":12.5}}}}";
					}
					else
					{
						var observed = reportedStatus ?? stateOn;
						var relayState = observed.ToString().ToLowerInvariant();
						var powerState = observed ? "ON" : "OFF";
						response = target switch
						{
							"/rpc" => "{\"result\":{}}",
							"/status" => $"{{\"relays\":[{{\"ison\":{relayState}}},{{\"ison\":{relayState}}}],\"meters\":[{{\"power\":0}},{{\"power\":8.5}}]}}",
							"/cm?cmnd=Status%2011" => $"{{\"StatusSTS\":{{\"POWER\":\"{powerState}\",\"POWER2\":\"{powerState}\"}}}}",
							"/cm?cmnd=Status%208" => "{\"StatusSNS\":{\"ENERGY\":{\"Power\":42}}}",
							_ => "{}",
						};
					}
					var bytes = Encoding.UTF8.GetBytes(response);
					await context.Response.OutputStream.WriteAsync(bytes, shutdown.Token).ConfigureAwait(false);
					context.Response.Close();
				}
			}
			catch (Exception exception) when (stopping && exception is HttpListenerException or ObjectDisposedException or InvalidOperationException or OperationCanceledException)
			{
			}
		}

		internal Request Next()
		{
			Assert.True(requests.TryDequeue(out var request));
			return request;
		}

		internal void ReleaseStatus() => statusRelease.TrySetResult();

		public void Dispose()
		{
			stopping = true;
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
