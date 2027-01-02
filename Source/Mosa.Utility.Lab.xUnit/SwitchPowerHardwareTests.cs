// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;
using Mosa.TestSupport;

namespace Mosa.Utility.Lab.xUnit;

public sealed class SwitchPowerHardwareTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public SwitchPowerHardwareTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine);

	public void Dispose() => sockets.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public void ServerCanBeDisposedImmediatelyAfterStartup()
	{
		using var server = new SwitchServer(sockets);
		Assert.StartsWith("http://127.0.0.1:", server.Url);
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
		Assert.True(status.On);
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
		Assert.True(status.On);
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
		Assert.True(status.On);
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
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true, NoPowerRegistry: true));
			var device = host.Devices.Register(new DeviceConfig
			{
				Name = "bench", Mac = "00-11-22-33-44-55", Kind = "physical", Power = kind, PowerAddress = server.Address,
			});
			PowerDriver.Cycle(host, device);
			var off = server.Next();
			var on = server.Next();

			if (kind == "shelly-gen2")
			{
				AssertRpc(off, "Switch.Set", 0, false);
				AssertRpc(on, "Switch.Set", 0, true);
			}
			else if (kind == "shelly-gen1")
			{
				Assert.Equal("/relay/0?turn=off", off.Target);
				Assert.Equal("/relay/0?turn=on", on.Target);
			}
			else
			{
				Assert.Equal("/cm?cmnd=Power1%20OFF", off.Target);
				Assert.Equal("/cm?cmnd=Power1%20ON", on.Target);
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
	public async Task PowerStatusReportsMeasuredStateAndWatts()
	{
		using var server = new SwitchServer(sockets);
		var home = Path.Combine(Path.GetTempPath(), "MosaLabStatus-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true, NoPowerRegistry: true));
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
			Assert.Equal("# device=bench power=on source=shelly-gen2 watts=12.5", await sockets.ReadLineAsync(reader));
			Assert.Equal("OK device=bench power=on", await sockets.ReadLineAsync(reader));
			AssertRpc(server.Next(), "Switch.GetStatus", 0, null);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData("ha-webhook")]
	[InlineData("shelly-gen1")]
	[InlineData("shelly-gen2")]
	[InlineData("tasmota")]
	[InlineData("generic-webhook")]
	public void RegistryLoadsPerKindFields(string kind)
	{
		if (!OperatingSystem.IsWindows())
			return;

		var path = @"Software\MOSA\LabTests\" + Guid.NewGuid().ToString("N");

		try
		{
			using var root = Registry.CurrentUser.CreateSubKey(path);
			using (var key = root.CreateSubKey(@"PowerSwitches\bench"))
			{
				key.SetValue("Kind", kind);
				key.SetValue("Name", "bench name");
				key.SetValue("Address", "example.test");
				key.SetValue("TokenOn", "on-token");
				key.SetValue("TokenOff", "off-token");
				key.SetValue("Relay", 2, RegistryValueKind.DWord);
				key.SetValue("UrlOn", "http://example.test/on");
				key.SetValue("UrlOff", "http://example.test/off");
			}

			using (var key = root.CreateSubKey(@"Devices\00-11-22-33-44-55"))
				key.SetValue("PowerSwitch", "bench");

			var registry = PowerSwitchRegistry.Load(root);
			Assert.True(registry.TryResolve("00-11-22-33-44-55", out _, out var powerSwitch));
			Assert.Equal(kind, powerSwitch.Kind);
			Assert.Equal("example.test", powerSwitch.Address);
			Assert.Equal("on-token", powerSwitch.TokenOn);
			Assert.Equal("off-token", powerSwitch.TokenOff);
			Assert.Equal(2, powerSwitch.Relay);
			Assert.Equal("http://example.test/on", powerSwitch.UrlOn);
			Assert.Equal("http://example.test/off", powerSwitch.UrlOff);
			Assert.Equal("bench name", powerSwitch.Name);
		}
		finally
		{
			Registry.CurrentUser.DeleteSubKeyTree(path);
		}
	}

	[Theory]
	[InlineData("shelly-gen2")]
	[InlineData("plug")]
	[InlineData("none")]
	public void MismatchedRegistryKindFailsAtStartup(string method)
	{
		if (!OperatingSystem.IsWindows())
			return;

		var path = @"Software\MOSA\LabTests\" + Guid.NewGuid().ToString("N");
		var home = Path.Combine(Path.GetTempPath(), "MosaLabMismatch-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var root = Registry.CurrentUser.CreateSubKey(path);
			using (var key = root.CreateSubKey(@"PowerSwitches\bench"))
			{
				key.SetValue("Kind", "shelly-gen1");
				key.SetValue("Address", "localhost");
				key.SetValue("Name", "bench");
			}

			using (var key = root.CreateSubKey(@"Devices\00-11-22-33-44-55"))
				key.SetValue("PowerSwitch", "bench");

			var folder = Path.Combine(home, "00-11-22-33-44-55-test");
			Directory.CreateDirectory(folder);
			File.WriteAllText(Path.Combine(folder, "device.txt"), $"name=test\nmac=00-11-22-33-44-55\nkind=physical\npower={method}\n");
			var snapshot = PowerSwitchRegistry.Load(root);
			var error = Assert.Throws<LabException>(() => LabHost.Start(new LabOptions(home, 0, null, null, true, PowerRegistry: true), null, () => snapshot));
			Assert.Equal("bad-config", error.Code);
			Assert.Contains("does not match", error.Message);
		}
		finally
		{
			Registry.CurrentUser.DeleteSubKeyTree(path);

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
		private readonly SocketTestSession sockets;
		private readonly HttpListener listener;
		private readonly Task pump;
		private readonly CancellationTokenSource shutdown = new();
		private readonly ConcurrentQueue<Request> requests = new ConcurrentQueue<Request>();
		private volatile bool stopping;
		internal string Address { get; }
		internal string Url => "http://" + Address + "/";

		internal SwitchServer(SocketTestSession sockets)
		{
			this.sockets = sockets;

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
					var context = await listener.GetContextAsync().ConfigureAwait(false);
					using var reader = new StreamReader(context.Request.InputStream);
					var body = await reader.ReadToEndAsync(shutdown.Token).ConfigureAwait(false);
					var target = context.Request.RawUrl;
					requests.Enqueue(new Request(context.Request.HttpMethod, target, body));
					var response = target switch
					{
						"/rpc" when body.Contains("Switch.GetStatus") => "{\"result\":{\"output\":true,\"apower\":12.5}}",
						"/rpc" => "{\"result\":{}}",
						"/status" => "{\"relays\":[{\"ison\":false},{\"ison\":true}],\"meters\":[{\"power\":0},{\"power\":8.5}]}",
						"/cm?cmnd=Status%2011" => "{\"StatusSTS\":{\"POWER\":\"ON\",\"POWER2\":\"ON\"}}",
						"/cm?cmnd=Status%208" => "{\"StatusSNS\":{\"ENERGY\":{\"Power\":42}}}",
						_ => "{}",
					};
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

		public void Dispose()
		{
			stopping = true;
			shutdown.Cancel();
			listener.Close();

			try
			{
				sockets.RunAsync("webhook pump stop", token => pump.WaitAsync(token)).GetAwaiter().GetResult();
			}
			finally
			{
				shutdown.Dispose();
			}
		}
	}
}
