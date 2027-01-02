// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text.Json;
using Microsoft.Win32;
using Xunit;
using Xunit.Abstractions;
using Mosa.TestSupport;

namespace Mosa.Utility.Lab.xUnit;

public sealed class PowerSwitchRegistryTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public PowerSwitchRegistryTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine);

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
	public void RegistryResolvesWebhookAndDerivedSharingBlocksBusyDevices()
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var webhook = new Webhook(sockets);
		using var fallback = new Webhook(sockets);
		using var registry = new RegistryFixture(webhook.Url);
		using var fixture = new Fixture(registry.Load);
		Assert.True(fixture.Host.PowerSwitches.TryResolve("00-11-22-33-44-55", out var switchName, out var powerSwitch));
		Assert.Equal("bench", switchName);
		Assert.Equal(webhook.Url + "on", powerSwitch.UrlOn);
		Assert.Equal(webhook.Url + "off", powerSwitch.UrlOff);
		Assert.Equal("registry payload name", powerSwitch.Name);
		var first = fixture.Device("first", "00-11-22-33-44-55", null, fallback.Url);
		Assert.DoesNotContain("power-shared=", File.ReadAllText(first.DeviceFilePath));
		var second = fixture.Device("second", "00-11-22-33-44-66", null, webhook.Url);
		var unrelated = fixture.Device("third", "00-11-22-33-44-77", "fallback", webhook.Url);
		Assert.True(PowerDriver.IsShared(fixture.Host, first));
		using var connection = fixture.Host.CreateLocalSession(out var session);

		second.ActiveRun = new Run { Device = second, Owner = session };
		var busy = Assert.Throws<LabException>(() => PowerDriver.On(fixture.Host, first));
		Assert.Equal("power-busy", busy.Code);
		Assert.Empty(webhook.Requests);

		busy = Assert.Throws<LabException>(() => PowerDriver.Cycle(fixture.Host, first));
		Assert.Equal("power-busy", busy.Code);
		second.ActiveRun = null;

		Assert.True(unrelated.TryAcquireLease(session, out _));
		PowerDriver.On(fixture.Host, first);
		AssertPayload(webhook, "on", "registry payload name");
		Assert.Empty(webhook.Requests);
		Assert.Empty(fallback.Requests);
		first.LastPowerAction = null;
	}

	[Fact]
	public void RegistryBackedCycleUsesOffThenOn()
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var webhook = new Webhook(sockets);
		using var registry = new RegistryFixture(webhook.Url);
		using var fixture = new Fixture(registry.Load);
		var device = fixture.Device("first", "00-11-22-33-44-55", null, webhook.Url);

		var stopwatch = System.Diagnostics.Stopwatch.StartNew();
		PowerDriver.Cycle(fixture.Host, device);
		Assert.True(stopwatch.Elapsed >= TimeSpan.FromSeconds(3));
		AssertPayload(webhook, "off", "registry payload name");
		AssertPayload(webhook, "on", "registry payload name");
		Assert.Empty(webhook.Requests);
		device.LastPowerAction = null;
	}

	[Fact]
	public void RegistryBackedOffPostsOnlyToOffHook()
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var webhook = new Webhook(sockets);
		using var registry = new RegistryFixture(webhook.Url);
		using var fixture = new Fixture(registry.Load);
		var device = fixture.Device("first", "00-11-22-33-44-55", null, webhook.Url);

		PowerDriver.Off(fixture.Host, device);
		AssertPayload(webhook, "off", "registry payload name");
		Assert.Empty(webhook.Requests);
	}

	[Fact]
	public void InvalidRegistrySwitchDoesNotUseFallback()
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var webhook = new Webhook(sockets);
		using var registry = new RegistryFixture(webhook.Url, "unknown");
		using var fixture = new Fixture(registry.Load);
		var device = fixture.Device("first", "00-11-22-33-44-55", null, webhook.Url);

		Assert.Equal("bad-config", Assert.Throws<LabException>(() => PowerDriver.On(fixture.Host, device)).Code);
		Assert.Empty(webhook.Requests);
	}

	[Theory]
	[InlineData("UrlOn")]
	[InlineData("UrlOff")]
	public void RegistryRequiresBothDirectionalUrls(string missingValue)
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var webhook = new Webhook(sockets);
		using var registry = new RegistryFixture(webhook.Url, missingValue: missingValue);
		using var fixture = new Fixture(registry.Load);
		var device = fixture.Device("first", "00-11-22-33-44-55", null, webhook.Url);

		Assert.Equal("bad-config", Assert.Throws<LabException>(() => PowerDriver.On(fixture.Host, device)).Code);
		Assert.Empty(webhook.Requests);
	}

	[Fact]
	public void UnmappedDeviceUsesDeviceConfigurationAndLegacySharing()
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var webhook = new Webhook(sockets);
		using var registry = new RegistryFixture(webhook.Url);
		using var fixture = new Fixture(registry.Load);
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
	public void NoPowerRegistrySkipsLoaderAndUsesDeviceConfiguration()
	{
		using var webhook = new Webhook(sockets);
		var calls = 0;
		using var fixture = new Fixture(() => { calls++; throw new InvalidOperationException("Registry loader must not run."); }, true);
		var device = fixture.Device("first", "00-11-22-33-44-55", "fallback switch", webhook.Url);

		Assert.False(fixture.Host.TryGetPowerSwitch("registry-only", out _));
		PowerDriver.On(fixture.Host, device);
		Assert.Equal(0, calls);
		AssertPayload(webhook, "on", "fallback switch");
		PowerDriver.Off(fixture.Host, device);
		AssertPayload(webhook, "off", "fallback switch");
		Assert.Empty(webhook.Requests);
	}

	[Fact]
	public void HomeDefinitionWinsOverRegistryAndDeviceAssociationWinsOverRegistryAssociation()
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var registryWebhook = new Webhook(sockets);
		using var homeWebhook = new Webhook(sockets);
		using var registry = new RegistryFixture(registryWebhook.Url);
		using var fixture = new Fixture(registry.Load);
		fixture.Host.HomePowerSwitches.Register("bench", new Dictionary<string, string>
		{
			["kind"] = "generic-webhook", ["url-on"] = homeWebhook.Url + "on", ["url-off"] = homeWebhook.Url + "off",
		});
		var device = fixture.Device("first", "00-11-22-33-44-55", null, registryWebhook.Url);
		PowerDriver.On(fixture.Host, device);
		AssertPayload(homeWebhook, "on", "bench");
		Assert.Empty(registryWebhook.Requests);
		device.LastPowerAction = null;

		device.ApplyConfig(device.Config with { PowerDevice = "undefined", PowerWebhookOn = homeWebhook.Url + "on" });
		PowerDriver.On(fixture.Host, device);
		AssertPayload(homeWebhook, "on", "undefined");
		Assert.Empty(registryWebhook.Requests);
		device.LastPowerAction = null;
	}

	[Fact]
	public void PlugUsesDirectionalHooksAndNameOnlyPayload()
	{
		using var webhook = new Webhook(sockets);
		using var fixture = new Fixture(() => new PowerSwitchRegistry(), true);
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
		using var fixture = new Fixture(() => new PowerSwitchRegistry(), true);
		var device = fixture.Device("first", "00-11-22-33-44-55", "fallback switch", webhook.Url);

		Assert.Equal("internal", Assert.Throws<LabException>(() => PowerDriver.Cycle(fixture.Host, device)).Code);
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

		internal Fixture(Func<PowerSwitchRegistry> load, bool skip = false)
		{
			Host = LabHost.Start(new LabOptions(home, 0, null, null, true, PowerRegistry: !skip), null, load);
		}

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

	[SupportedOSPlatform("windows")]
	private sealed class RegistryFixture : IDisposable
	{
		private readonly string path = @"Software\MOSA\LabTests\" + Guid.NewGuid().ToString("N");
		private readonly RegistryKey root;

		internal RegistryFixture(string url, string kind = "generic-webhook", string missingValue = null)
		{
			root = Registry.CurrentUser.CreateSubKey(path);
			using var power = root.CreateSubKey(@"PowerSwitches\bench");
			power.SetValue("Kind", kind);

			if (missingValue != "UrlOn")
				power.SetValue("UrlOn", url + "on");

			if (missingValue != "UrlOff")
				power.SetValue("UrlOff", url + "off");

			power.SetValue("Name", "registry payload name");
			using var first = root.CreateSubKey(@"Devices\00:11:22:33:44:55");
			first.SetValue("PowerSwitch", "bench");
			using var second = root.CreateSubKey(@"Devices\00-11-22-33-44-66");
			second.SetValue("PowerSwitch", "BENCH");
		}

		internal PowerSwitchRegistry Load() => PowerSwitchRegistry.Load(root);

		public void Dispose()
		{
			root.Dispose();
			Registry.CurrentUser.DeleteSubKeyTree(path);
		}
	}

	private sealed class Webhook : IDisposable
	{
		private readonly SocketTestSession sockets;
		private readonly HttpListener listener;
		private readonly Task pump;
		private bool stopping;

		internal string Url { get; }
		internal ConcurrentQueue<(string Method, string Path, string Body)> Requests { get; } = new ConcurrentQueue<(string Method, string Path, string Body)>();

		internal Webhook(SocketTestSession sockets, bool failOn = false)
		{
			this.sockets = sockets;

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
					var context = await listener.GetContextAsync();
					using var reader = new StreamReader(context.Request.InputStream);
					Requests.Enqueue((context.Request.HttpMethod, context.Request.Url.AbsolutePath, await reader.ReadToEndAsync()));

					if (failOn && context.Request.Url.AbsolutePath == "/power/on")
						context.Response.StatusCode = 500;

					context.Response.Close();
				}
			}
			catch (Exception exception) when (Volatile.Read(ref stopping)
				&& exception is HttpListenerException or ObjectDisposedException or InvalidOperationException)
			{
			}
		}

		public void Dispose()
		{
			Volatile.Write(ref stopping, true);
			listener.Stop();

			try
			{
				sockets.RunAsync("webhook pump stop", token => pump.WaitAsync(token)).GetAwaiter().GetResult();
			}
			finally
			{
				listener.Close();
			}
		}
	}
}
