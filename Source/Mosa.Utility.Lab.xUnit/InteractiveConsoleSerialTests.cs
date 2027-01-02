// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Mosa.Tool.Lab;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class InteractiveConsoleSerialTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public InteractiveConsoleSerialTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine, TimeSpan.FromSeconds(60));

	public void Dispose() => sockets.DisposeAsync().AsTask().GetAwaiter().GetResult();

	private void Pump(ConcurrentQueue<Action> updates, ConsoleModel model, Func<bool> done)
		=> PumpAsync(updates, model, done).GetAwaiter().GetResult();

	private Task PumpAsync(ConcurrentQueue<Action> updates, ConsoleModel model, Func<bool> done)
		=> sockets.RunAsync("console update", async token =>
		{
			while (!done())
			{
				token.ThrowIfCancellationRequested();

				while (updates.TryDequeue(out var update))
					update();

				model.EnsureSelection();
				await Task.Delay(10, token).ConfigureAwait(false);
			}
		});

	[Fact]
	public void PhysicalSerialStreamsOnlyForTheSelectedDevice()
	{
		var home = Path.Combine(Path.GetTempPath(), "mosa-lab-serial-" + Guid.NewGuid().ToString("N"));
		var serial = new TcpListener(IPAddress.Loopback, 0);
		serial.Start();

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var owner = sockets.Run("lab client connect", host, () => new LabClient("127.0.0.1", host.BoundPort));
			var serialPort = ((IPEndPoint)serial.LocalEndpoint).Port;

			owner.Register("alpha", new Dictionary<string, string> { ["mac"] = "02:00:00:00:00:01" });
			owner.Register("bravo", new Dictionary<string, string>
			{
				["mac"] = "02:00:00:00:00:02",
				["kind"] = "physical",
				["serial"] = $"tcp:127.0.0.1:{serialPort}",
			});

			var updates = new ConcurrentQueue<Action>();
			var model = new ConsoleModel("127.0.0.1", host.BoundPort);
			using var console = new ConsoleSession(model, new KeyDispatcher(model), updates.Enqueue);

			Assert.True(sockets.Run("console connect", host, console.TryConnect));
			console.Start();
			Pump(updates, model, () => model.Find("bravo") != null && model.SelectedName == "alpha");
			console.Select("alpha");
			model.Select("bravo");
			console.Select("bravo");

			using var peer = sockets.RunAsync("selected serial connection", async token => await serial.AcceptTcpClientAsync(token)).GetAwaiter().GetResult();
			sockets.RunAsync("send selected serial", token => peer.GetStream().WriteAsync("hello from bravo\n"u8.ToArray(), token).AsTask()).GetAwaiter().GetResult();
			Pump(updates, model, () => model.Serial?.Count > 0);

			Assert.Equal("hello from bravo", model.Serial[0]);

			model.Select("alpha");
			console.Select("alpha");
			sockets.RunAsync("send unselected serial", token => peer.GetStream().WriteAsync("must not be retained\n"u8.ToArray(), token).AsTask()).GetAwaiter().GetResult();
			console.Send("status", model.SelectedName);
			Pump(updates, model, () => model.Log.Any(entry => entry.Text == "OK status"));

			Assert.Equal(1, model.ScrollbackFor("bravo").Count);
		}
		finally
		{
			serial.Stop();
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task SelectedRunningDeviceSeedsItsSerialPaneFromTheRunLogThenStreamsLive()
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-lab-serial-seed-" + Guid.NewGuid().ToString("N"));
		var image = Path.Combine(root, "image");
		Directory.CreateDirectory(Path.Combine(image, "files"));
		File.WriteAllBytes(Path.Combine(image, "kernel.bin"), "MOSA-KERNEL-TEST-BYTES"u8.ToArray());
		File.WriteAllText(Path.Combine(image, "files", "TEST.TXT"), "This is a test file.");
		File.WriteAllText(Path.Combine(image, "manifest.txt"), "name=Nova\nplatform=x64\nprofile=SMP\nbuild=b7\nform=loose\nartifact=kernel.bin\nfile=TEST.TXT,20\n");

		static string ReadLiveSerialLog(string path)
		{
			using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			using var reader = new StreamReader(file);

			return reader.ReadToEnd();
		}

		try
		{
			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, true));
			using var owner = await sockets.RunBlockingAsync("lab client connect", host, () => new LabClient("127.0.0.1", host.BoundPort));
			owner.Register("alpha", new Dictionary<string, string> { ["mac"] = "02:00:00:00:00:01" });
			owner.Register("bravo", new Dictionary<string, string>
			{
				["mac"] = "02:00:00:00:00:02",
				["kind"] = "physical",
				["platform"] = "x64",
				["serial"] = "udp",
			});
			owner.FileImage("bravo", image);
			owner.Execute("on-disconnect device=bravo keep");
			owner.Run("bravo", timeoutSeconds: 120, serialMode: "milestones");

			try
			{
				var home = Path.Combine(root, "home");
				var runRecord = Directory.GetFiles(home, "run.txt", SearchOption.AllDirectories).Single();
				var runFolder = Path.GetDirectoryName(runRecord);
				var runToken = File.ReadAllLines(runRecord).Single(line => line.StartsWith("token=", StringComparison.Ordinal))["token=".Length..];
				var serialLog = Path.Combine(runFolder, "serial.log");
				using var guest = new TcpClient();
				await sockets.RunAsync("connect guest", token => guest.ConnectAsync("127.0.0.1", host.BoundPort, token).AsTask());
				var stream = guest.GetStream();
				var greeting = await sockets.RunAsync("read guest greeting", async token =>
				{
					var bytes = new List<byte>();
					var next = new byte[1];

					while (await stream.ReadAsync(next, token) != 0 && next[0] != '\n')
						bytes.Add(next[0]);

					return System.Text.Encoding.ASCII.GetString(bytes.ToArray());
				});
				Assert.StartsWith("* lab ready", greeting);

				await sockets.RunAsync("send guest token", token => stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(runToken + "\n"), token).AsTask());
				await sockets.RunAsync("send earlier serial", token => stream.WriteAsync("before selection\n"u8.ToArray(), token).AsTask());
				await sockets.RunAsync("wait for earlier serial capture", async token =>
				{
					while (!ReadLiveSerialLog(serialLog).Contains("before selection", StringComparison.Ordinal))
						await Task.Delay(10, token);
				});

				var updates = new ConcurrentQueue<Action>();
				var model = new ConsoleModel("127.0.0.1", host.BoundPort);
				using var console = new ConsoleSession(model, new KeyDispatcher(model), updates.Enqueue);
				Assert.True(await sockets.RunBlockingAsync("console connect", host, console.TryConnect));
				console.Start();
				await PumpAsync(updates, model, () => model.Find("bravo")?.ActiveRun != null && model.SelectedName == "alpha");
				console.Select("alpha");

				// A queued command completes only after the initial reload has subscribed to every device.
				console.Send("status", model.SelectedName);
				await PumpAsync(updates, model, () => model.Log.Any(entry => entry.Text == "OK status"));
				var statusReplies = model.Log.Count(entry => entry.Text == "OK status");

				owner.SetActivity("bravo", "Testing", "serial milestone");
				await PumpAsync(updates, model, () => model.Log.Any(entry => entry.Text.Contains("activity status=Testing", StringComparison.Ordinal)));
				await sockets.RunAsync("send unselected serial", token => stream.WriteAsync("still unselected\n"u8.ToArray(), token).AsTask());
				await sockets.RunAsync("wait for unselected serial capture", async token =>
				{
					while (!ReadLiveSerialLog(serialLog).Contains("still unselected", StringComparison.Ordinal))
						await Task.Delay(10, token);
				});
				console.Send("status", model.SelectedName);
				await PumpAsync(updates, model, () => model.Log.Count(entry => entry.Text == "OK status") > statusReplies);

				Assert.Equal(0, model.ScrollbackFor("bravo").Count);
				model.Select("bravo");
				console.Select("bravo");
				await PumpAsync(updates, model, () => model.Serial?.Count >= 2);
				Assert.Equal("before selection", model.Serial[0]);
				Assert.Equal("still unselected", model.Serial[1]);

				await sockets.RunAsync("send selected live serial", token => stream.WriteAsync("live output\n"u8.ToArray(), token).AsTask());
				await PumpAsync(updates, model, () => model.Serial.Count >= 3);
				Assert.Equal("live output", model.Serial[2]);
			}
			finally
			{
				var device = host.Devices.Find("bravo");

				if (device.ActiveRun != null)
				{
					host.AbortRun(device.ActiveRun);
					SpinWait.SpinUntil(() => device.ActiveRun == null, TimeSpan.FromSeconds(5));
				}

				device.LastPowerAction = null;
			}
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void UnavailablePhysicalSerialIsReportedInTheConsole()
	{
		var home = Path.Combine(Path.GetTempPath(), "mosa-lab-serial-error-" + Guid.NewGuid().ToString("N"));
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var other = sockets.Run("lab client connect", host, () => new LabClient("127.0.0.1", host.BoundPort));
			other.Register("bench", new Dictionary<string, string>
			{
				["mac"] = "02:00:00:00:00:03",
				["kind"] = "physical",
				["serial"] = $"tcp:127.0.0.1:{port}",
			});

			var updates = new ConcurrentQueue<Action>();
			var model = new ConsoleModel("127.0.0.1", host.BoundPort);
			using var console = new ConsoleSession(model, new KeyDispatcher(model), updates.Enqueue);
			Assert.True(sockets.Run("console connect", host, console.TryConnect));
			console.Start();
			Pump(updates, model, () => model.SelectedName == "bench");
			console.Select("bench");
			Pump(updates, model, () => model.Log.Any(entry => entry.Text.StartsWith("ERR no-serial", StringComparison.Ordinal)));

			listener = new TcpListener(IPAddress.Loopback, port);
			listener.Start();
			console.Refresh();
			using var peer = sockets.RunAsync("retry serial connection", async token => await listener.AcceptTcpClientAsync(token)).GetAwaiter().GetResult();
			sockets.RunAsync("send recovered serial", token => peer.GetStream().WriteAsync("recovered\n"u8.ToArray(), token).AsTask()).GetAwaiter().GetResult();
			Pump(updates, model, () => model.ScrollbackFor("bench").Count > 0);
			Assert.Equal("recovered", model.ScrollbackFor("bench")[0]);
		}
		finally
		{
			listener.Stop();
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void VirtualPowerEventsUpdateStateWithoutClaimingPhysicalDevicesAreRunning()
	{
		var model = new ConsoleModel("localhost", 4100);
		model.ApplyDeviceList(new[] { "# device=vm kind=virtual-qemu state=free", "# device=bench kind=physical state=free" });
		model.ApplyStatus(new[] { "# device=vm state=free power=on" });
		Assert.Equal("running", model.Find("vm").State);

		model.ApplyLine("* device=vm child-exited code=1");
		Assert.Equal("off", model.Find("vm").State);
		model.ApplyLine("* device=vm power=on method=qemu");
		model.ApplyLine("* device=bench power=on method=plug");
		Assert.Equal("running", model.Find("vm").State);
		Assert.Equal("idle", model.Find("bench").State);
	}

	[Fact]
	public void PeriodicRefreshFindsSilentDeviceChangesWithinThreeSeconds()
	{
		var home = Path.Combine(Path.GetTempPath(), "mosa-lab-refresh-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var owner = sockets.Run("lab client connect", host, () => new LabClient("127.0.0.1", host.BoundPort));
			owner.Register("alpha", new Dictionary<string, string> { ["mac"] = "02:00:00:00:00:11" });
			owner.Register("bravo", new Dictionary<string, string> { ["mac"] = "02:00:00:00:00:12" });

			var updates = new ConcurrentQueue<Action>();
			var model = new ConsoleModel("127.0.0.1", host.BoundPort);
			using var console = new ConsoleSession(model, new KeyDispatcher(model), updates.Enqueue);
			Assert.True(sockets.Run("console connect", host, console.TryConnect));
			console.Start();
			console.Send("status", null);
			Pump(updates, model, () => model.Devices.Count == 2 && model.Log.Any(entry => entry.Text == "OK status"));

			foreach (var name in new[] { "alpha", "bravo" })
			{
				var device = host.Devices.Find(name);
				var text = device.Config.ToText().Replace("enabled=true", "enabled=false", StringComparison.Ordinal);
				Assert.True(DeviceConfig.TryParse(text, out var config, out var error), error);
				device.ApplyConfig(config);
			}

			var timer = System.Diagnostics.Stopwatch.StartNew();
			Pump(updates, model, () => model.Find("alpha").State == "disabled" && model.Find("bravo").State == "disabled");
			Assert.True(timer.Elapsed < TimeSpan.FromSeconds(3), $"Refresh took {timer.Elapsed}.");
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[QemuFact]
	public void ManualQemuStreamsSerialAndUpdatesBothExistingAndNewConsoles()
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-lab-console-qemu-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var image = new byte[512];
			new byte[] { 0xBA, 0xF8, 0x03, 0xB0, 0x41, 0xEE, 0xB0, 0x58, 0xEE, 0xB9, 0xFF, 0xFF, 0xE2, 0xFE, 0xEB, 0xF8 }.CopyTo(image, 0);
			image[510] = 0x55;
			image[511] = 0xAA;
			var imagePath = Path.Combine(root, "boot.img");
			File.WriteAllBytes(imagePath, image);
			new ImageManifest("BootTest", "x64", "Raw", "t1", "image", "boot.img", Array.Empty<ImageManifest.FileEntry>())
				.Save(Path.Combine(root, "manifest.txt"));

			using var host = LabHost.Start(new LabOptions(Path.Combine(root, "home"), 0, null, null, true));
			using var owner = sockets.Run("lab client connect", host, () => new LabClient("127.0.0.1", host.BoundPort));
			owner.Register("vm", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			owner.FileImage("vm", imagePath, Path.Combine(root, "manifest.txt"));

			var updates = new ConcurrentQueue<Action>();
			var model = new ConsoleModel("127.0.0.1", host.BoundPort);
			using var console = new ConsoleSession(model, new KeyDispatcher(model), updates.Enqueue);
			Assert.True(sockets.Run("console connect", host, console.TryConnect));
			console.Start();
			console.Send("status", null);
			Pump(updates, model, () => model.Find("vm")?.State == "off" && model.Log.Any(entry => entry.Text == "OK status"));
			console.Select("vm");

			Assert.StartsWith("OK", sockets.Run("power on", owner, () => owner.Execute("power device=vm on"))[^1]);
			Pump(updates, model, () => model.Find("vm").State == "running" && model.Serial?.Count > 0 && model.Serial[0].Contains('X'));
			Assert.StartsWith("AX", model.Serial[0]);

			string QemuName()
			{
				var qemu = host.Devices.Find("vm").Qemu;
				sockets.RunAsync("wait for QMP", async token =>
				{
					while (!qemu.Qmp.Connected)
						await Task.Delay(10, token);
				}).GetAwaiter().GetResult();

				using var name = System.Text.Json.JsonDocument.Parse(qemu.Qmp.Execute("query-name"));
				return name.RootElement.GetProperty("name").GetString();
			}

			Assert.Equal($"mosa-lab-{host.InstanceId}-vm-1", QemuName());
			Assert.Contains(owner.Execute("status"), line => line.StartsWith("# device=vm state=leased power=on power-since=", StringComparison.Ordinal));

			var laterUpdates = new ConcurrentQueue<Action>();
			var later = new ConsoleModel("127.0.0.1", host.BoundPort);
			using var laterConsole = new ConsoleSession(later, new KeyDispatcher(later), laterUpdates.Enqueue);
			Assert.True(sockets.Run("second console connect", host, laterConsole.TryConnect));
			laterConsole.Start();
			Pump(laterUpdates, later, () => later.Find("vm")?.State == "running" && later.SelectedName == "vm");
			laterConsole.Select("vm");
			Pump(laterUpdates, later, () => later.Serial?.Count > 0);

			Assert.StartsWith("OK", sockets.Run("power off", owner, () => owner.Execute("power device=vm off"))[^1]);
			Pump(updates, model, () => model.Find("vm").State == "off");
			Pump(laterUpdates, later, () => later.Find("vm").State == "off");

			Assert.StartsWith("OK", sockets.Run("power on again", owner, () => owner.Execute("power device=vm on"))[^1]);
			Assert.Equal($"mosa-lab-{host.InstanceId}-vm-2", QemuName());
			Assert.StartsWith("OK", sockets.Run("power off again", owner, () => owner.Execute("power device=vm off"))[^1]);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
