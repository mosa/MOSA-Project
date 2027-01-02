// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;
using Xunit.Abstractions;
using Mosa.TestSupport;

namespace Mosa.Utility.Lab.xUnit;

public sealed class DevicePowerPolicyTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public DevicePowerPolicyTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine, TimeSpan.FromSeconds(60));

	public void Dispose() => sockets.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Theory]
	[InlineData(null, 600)]
	[InlineData("45", 45)]
	[InlineData("1.5", 2)]
	[InlineData("none", null)]
	public async Task ProfileCountdownArmsAtPowerOn(string setting, int? expected)
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await client.Command("select first"));

		if (setting != null)
			Assert.StartsWith("OK", (await client.Command("config power-off-after=" + setting))[^1]);

		Assert.Null(device.OffInSeconds);
		Assert.Equal(new[] { "OK device=first power=on" }, await client.Command("power on"));
		Assert.Equal(expected, device.OffInSeconds);
		var show = await client.Command("show");
		Assert.Contains("# device=first power-off-after=" + (setting ?? "600"), show);
		Assert.Contains("power-off-after=" + (setting ?? "600"), File.ReadAllText(device.DeviceFilePath));
	}

	[Theory]
	[InlineData("7", 7)]
	[InlineData("none", null)]
	[InlineData(null, null)]
	public async Task ManualPowerOffOverridesOnlyThisBoot(string duration, int? expected)
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await client.Command("select first"));
		Assert.StartsWith("OK", (await client.Command("config power-off-after=90"))[^1]);
		Assert.Equal(new[] { "OK device=first power=on" }, await client.Command("power on"));
		Assert.Equal(90, device.OffInSeconds);

		Assert.StartsWith("OK", (await client.Command("power off" + (duration == null ? "" : " " + duration)))[^1]);
		Assert.Equal(expected, device.OffInSeconds);
		Assert.Equal(90, device.Config.PowerOffAfter);
		Assert.Contains("power-off-after=90", File.ReadAllText(device.DeviceFilePath));
		Assert.Equal(new[] { "OK device=first power=on" }, await client.Command("power on"));
		Assert.Equal(90, device.OffInSeconds);
	}

	[Fact]
	public async Task ConfigChangeAppliesOnlyAtTheNextPowerOn()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await client.Command("select first"));
		Assert.Equal(new[] { "OK device=first power=on" }, await client.Command("power on"));
		Assert.Equal(600, device.OffInSeconds);
		Assert.StartsWith("OK", (await client.Command("config power-off-after=25"))[^1]);
		Assert.Equal(600, device.OffInSeconds);
		Assert.Equal(25, device.Config.PowerOffAfter);

		Assert.Equal(new[] { "OK device=first power=on" }, await client.Command("power on"));
		Assert.Equal(25, device.OffInSeconds);
		Assert.StartsWith("OK", (await client.Command("config power-off-after=none"))[^1]);
		Assert.Equal(25, device.OffInSeconds);
		Assert.Equal(new[] { "OK device=first power=on" }, await client.Command("power on"));
		Assert.Null(device.OffInSeconds);
	}

	[Fact]
	public async Task CycleRearmsTheProfileCountdown()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await client.Command("select first"));
		Assert.StartsWith("OK", (await client.Command("config power-off-after=30"))[^1]);
		await fixture.Arm(client, "power off 5", "OK device=first off-in=5");

		Assert.Equal(new[] { "OK device=first power=on" }, await client.Command("power cycle"));
		Assert.Equal(30, device.OffInSeconds);
		Assert.Equal(2, power.Requests.Count);
	}

	[Fact]
	public async Task TimedOffRearmsFromTheLatestCommandAndCanBeDisarmed()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await client.Command("select first"));
		Assert.Null(device.OffInSeconds);

		await fixture.Arm(client, "power off 10", "OK device=first off-in=10");
		fixture.Clock.Advance(TimeSpan.FromMilliseconds(2500));
		Assert.Equal(8, device.OffInSeconds);
		Assert.Contains(await client.Command("power status"), line => line.StartsWith("# device=first ") && line.Contains("off-in=8"));

		await fixture.Arm(client, "power off 10", "OK device=first off-in=10");
		fixture.Clock.Advance(TimeSpan.FromSeconds(8));
		Assert.Equal(2, device.OffInSeconds);
		Assert.Empty(power.Requests);
		Assert.Equal(new[] { "OK device=first off-in=none" }, await client.Command("power off none"));
		Assert.Null(device.OffInSeconds);
		fixture.Clock.Advance(TimeSpan.FromSeconds(20));
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Empty(power.Requests);
	}

	[Fact]
	public async Task FractionalSecondsUseCeilingForStatusAndExpireAtTheDeadline()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();

		await fixture.Arm(client, "power device=first off 1.5", "OK device=first off-in=1.5");
		Assert.Equal(2, device.OffInSeconds);
		Assert.Contains(await client.Command("power device=first status"), line => line.StartsWith("# device=first ") && line.Contains("off-in=2"));
		fixture.Clock.Advance(TimeSpan.FromMilliseconds(501));
		Assert.Equal(1, device.OffInSeconds);
		Assert.Empty(power.Requests);
		fixture.Clock.Advance(TimeSpan.FromMilliseconds(999));
		await Eventually(() => !power.Requests.IsEmpty);
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Null(device.OffInSeconds);
		Assert.Single(power.Requests);
	}

	[Fact]
	public async Task ZeroSecondCountdownExpiresImmediately()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		await fixture.Arm(client, "power device=first off 0", "OK device=first off-in=0");

		fixture.Clock.Advance(TimeSpan.Zero);
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Null(device.OffInSeconds);
		Assert.Single(power.Requests);
	}

	[Fact]
	public async Task ImmediateOffClearsPendingCountdown()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		await fixture.Arm(client, "power device=first off 5", "OK device=first off-in=5");
		Assert.Equal(new[] { "OK device=first power=off" }, await client.Command("power device=first off"));
		Assert.Null(device.OffInSeconds);
		fixture.Clock.Advance(TimeSpan.FromSeconds(10));
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Single(power.Requests);
	}

	[Fact]
	public async Task CountdownSurvivesDisconnectAndAbortsActiveRun()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await client.Command("select first"));
		var run = fixture.Run(device, client.Session);
		await fixture.Arm(client, "power off 3", "OK device=first off-in=3");
		client.Disconnect();
		Assert.False(run.Finished);
		Assert.Empty(power.Requests);

		fixture.Clock.Advance(TimeSpan.FromSeconds(3));
		await Eventually(() => run.FinishTask != null && run.FinishTask.IsCompleted && !power.Requests.IsEmpty);
		await sockets.RunAsync("run completion", token => run.FinishTask.WaitAsync(token));
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.True(run.Aborted);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
		Assert.Null(device.ActiveRun);
		Assert.Null(device.OffInSeconds);
	}

	[Fact]
	public async Task AllTargetsHavePerDeviceRepliesAndOtherCommandsRejectAll()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var first = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		var second = fixture.Device("second", "00-11-22-33-44-02", power.Url);
		using var client = fixture.Connect();

		var before = fixture.Clock.Created;
		var reply = await client.Command("power device=all off 30");
		Assert.Equal("OK devices=2", reply[^1]);
		Assert.Equal(3, reply.Length);
		Assert.Contains("# device=first off-in=30", reply);
		Assert.Contains("# device=second off-in=30", reply);
		await Eventually(() => fixture.Clock.Created >= before + 2);
		Assert.Equal(30, first.OffInSeconds);
		Assert.Equal(30, second.OffInSeconds);

		reply = await client.Command("on-disconnect device=all shutdown");
		Assert.Equal("OK devices=2", reply[^1]);
		Assert.Equal(3, reply.Length);
		Assert.Contains("# device=first on-disconnect=shutdown", reply);
		Assert.Contains("# device=second on-disconnect=shutdown", reply);
		Assert.Equal("shutdown", first.OnDisconnectPolicy);
		Assert.Equal("shutdown", second.OnDisconnectPolicy);

		reply = await client.Command("power device=all off none");
		Assert.Equal("OK devices=2", reply[^1]);
		Assert.Equal(3, reply.Length);
		Assert.Contains("# device=first off-in=none", reply);
		Assert.Contains("# device=second off-in=none", reply);
		Assert.Null(first.OffInSeconds);
		Assert.Null(second.OffInSeconds);
		Assert.StartsWith("ERR ", (await client.Command("power device=all on"))[^1]);
		Assert.StartsWith("ERR ", (await client.Command("boot-options device=all test=1"))[^1]);
	}

	[Theory]
	[InlineData("power device=all off 30")]
	[InlineData("on-disconnect device=all shutdown")]
	public async Task AllMutationsPreflightEveryDevicesLease(string command)
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var first = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		var second = fixture.Device("second", "00-11-22-33-44-02", power.Url);
		using var owner = fixture.Connect();
		using var other = fixture.Connect();
		Assert.Equal(new[] { "OK device=second on-disconnect=keep" }, await other.Command("on-disconnect device=second keep"));

		Assert.StartsWith("ERR device-busy", (await owner.Command(command))[^1]);
		Assert.Null(first.LeaseHolder);
		Assert.Null(first.OffInSeconds);
		Assert.Null(second.OffInSeconds);
		Assert.Equal("keep", first.OnDisconnectPolicy);
		Assert.Equal("keep", second.OnDisconnectPolicy);
		Assert.Empty(power.Requests);
	}

	[Fact]
	public async Task AnotherSessionsRunIsAbortableOnlyAfterItDisconnects()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var owner = fixture.Connect();
		using var other = fixture.Connect();
		var run = fixture.Run(device, owner.Session);

		var refused = (await other.Command("abort device=first"))[^1];
		Assert.StartsWith("ERR device-busy", refused);
		Assert.Contains("run=1", refused);
		Assert.False(run.Aborted);

		owner.Disconnect();
		Assert.Equal("OK device=first run=1 aborting", (await other.Command("abort device=first"))[^1]);
		await sockets.RunAsync("run completion", token => run.FinishTask.WaitAsync(token));
		Assert.True(run.Aborted);
	}

	[Fact]
	public async Task OnlyARunningSwitchMateLocksSharedPower()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		fixture.Device("first", "00-11-22-33-44-01", power.Url, true);
		var second = fixture.Device("second", "00-11-22-33-44-02", power.Url, true);
		using var owner = fixture.Connect();
		using var other = fixture.Connect();
		Assert.StartsWith("OK", (await other.Command("on-disconnect device=second keep"))[^1]);
		Assert.True(second.IsLeased);

		Assert.StartsWith("OK", (await owner.Command("power device=first on"))[^1]);

		fixture.Run(second, other.Session);
		Assert.StartsWith("ERR power-busy", (await owner.Command("power device=first off"))[^1]);
		second.ActiveRun = null;
	}

	[Fact]
	public async Task ExplicitKeepOverridesShutdownAndShowReportsRuntimeState()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var owner = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await owner.Command("select first"));
		Assert.Equal(new[] { "OK device=first on-disconnect=shutdown" }, await owner.Command("on-disconnect shutdown"));
		Assert.Equal(new[] { "OK device=first on-disconnect=keep" }, await owner.Command("on-disconnect keep"));
		await fixture.Arm(owner, "power off 60", "OK device=first off-in=60");
		var lines = await owner.Command("show");
		Assert.Contains("# device=first on-disconnect=keep", lines);
		Assert.Contains("# device=first off-in=60", lines);
		Assert.StartsWith("ERR ", (await owner.Command("status device=all"))[^1]);
		var run = fixture.Run(device, owner.Session);

		owner.Disconnect();
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Same(run, device.ActiveRun);
		Assert.False(run.Aborted);
		Assert.Equal(60, device.OffInSeconds);
		Assert.Empty(power.Requests);
	}

	[Fact]
	public async Task RepeatedSessionDisposalSchedulesShutdownOnlyOnce()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var owner = fixture.Connect();
		Assert.Equal(new[] { "OK device=first on-disconnect=shutdown" }, await owner.Command("on-disconnect device=first shutdown"));

		await Task.WhenAll(Task.Run(owner.Session.Dispose), Task.Run(owner.Session.Dispose));
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Single(power.Requests);
	}

	[Fact]
	public async Task DefaultKeepLeavesRunAndPowerUntouchedOnDisconnect()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.Equal("keep", device.OnDisconnectPolicy);
		Assert.Equal(new[] { "OK selected=first" }, await client.Command("select first"));
		var run = fixture.Run(device, client.Session);

		client.Disconnect();
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.False(run.Finished);
		Assert.Same(run, device.ActiveRun);
		Assert.Empty(power.Requests);
	}

	[Fact]
	public async Task ShutdownOnlyRunsForTheSessionHoldingTheDevice()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var owner = fixture.Connect();
		using var other = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await owner.Command("select first"));
		Assert.Equal(new[] { "OK device=first on-disconnect=shutdown" }, await owner.Command("on-disconnect shutdown"));
		var run = fixture.Run(device, owner.Session);
		Assert.Equal(new[] { "OK selected=first" }, await other.Command("select first"));
		other.Disconnect();
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.False(run.Finished);
		Assert.Empty(power.Requests);

		owner.Disconnect();
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.True(run.Finished);
		await sockets.RunAsync("run completion", token => run.FinishTask.WaitAsync(token));
		Assert.True(run.Aborted);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
		Assert.Null(device.ActiveRun);
		Assert.NotEmpty(power.Requests);
	}

	[QemuTheory]
	[InlineData("power on")]
	[InlineData("run timeout=60")]
	public async Task QemuStartsAndResetArmTheProfileCountdown(string command)
	{
		var executable = QemuDevice.FindExecutable(new DeviceConfig { Platform = "x64" });

		using var fixture = new Fixture();
		var device = fixture.Host.Devices.Register(new DeviceConfig
		{
			Name = "qemu", Mac = "52-54-00-aa-00-01", Kind = "virtual-qemu", Platform = "x64", QemuExe = executable,
		});
		var image = new byte[512];
		image[0] = 0xEB;
		image[1] = 0xFE;
		image[510] = 0x55;
		image[511] = 0xAA;
		var path = Path.Combine(fixture.Root, "boot.img");
		File.WriteAllBytes(path, image);
		new ImageManifest("Test", "x64", "Raw", "1", "image", "boot.img", Array.Empty<ImageManifest.FileEntry>())
			.Save(Path.Combine(fixture.Root, "manifest.txt"));
		using var owner = fixture.Connect();
		Assert.Equal(new[] { "OK selected=qemu" }, await owner.Command("select qemu"));
		Assert.StartsWith("OK", (await owner.Command("file image=" + Channel.Quote(path) + " manifest=" + Channel.Quote(Path.Combine(fixture.Root, ImageManifest.FileName))))[^1]);

		Assert.StartsWith("OK", (await owner.Command(command))[^1]);
		Assert.Equal(600, device.OffInSeconds);
		Assert.True(device.Qemu.IsRunning);
		await Eventually(() => device.Qemu.Qmp.Connected);
		Assert.StartsWith("OK", (await owner.Command("config power-off-after=75"))[^1]);
		Assert.Equal(600, device.OffInSeconds);
		Assert.Equal(new[] { "OK device=qemu reset" }, await owner.Command("reset"));
		Assert.Equal(75, device.OffInSeconds);

		var home = new LabHome(fixture.Root);
		Assert.Single(home.LoadInstanceRecord().Children);
		Assert.True(device.Qemu.IsRunning, "QEMU exited before the shutdown observer was attached.");
		var exitDelivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		device.Qemu.Exited += _ => exitDelivered.TrySetResult();

		fixture.Host.Dispose();
		Assert.True(exitDelivered.Task.IsCompleted, "Host disposal returned before QEMU exit was reported.");
		await sockets.RunAsync("event wait", token => exitDelivered.Task.WaitAsync(token));
		Assert.Null(home.LoadInstanceRecord());
	}

	[QemuFact]
	public async Task DisconnectShutdownStopsQemuAndReleasesImage()
	{
		var executable = QemuDevice.FindExecutable(new DeviceConfig { Platform = "x64" });

		using var fixture = new Fixture();
		var device = fixture.Host.Devices.Register(new DeviceConfig
		{
			Name = "qemu", Mac = "52-54-00-aa-00-01", Kind = "virtual-qemu", Platform = "x64", QemuExe = executable,
		});
		var image = new byte[512];
		image[0] = 0xEB;
		image[1] = 0xFE;
		image[510] = 0x55;
		image[511] = 0xAA;
		var path = Path.Combine(fixture.Root, "boot.img");
		File.WriteAllBytes(path, image);
		device.Qemu = new QemuDevice(device);
		device.Qemu.Start(fixture.Host, path, Path.Combine(fixture.Root, "qemu-serial.log"));
		using var process = System.Diagnostics.Process.GetProcessById(device.Qemu.Pid);
		Assert.False(process.HasExited);
		using var owner = fixture.Connect();
		Assert.Equal(new[] { "OK selected=qemu" }, await owner.Command("select qemu"));
		Assert.Equal(new[] { "OK device=qemu on-disconnect=shutdown" }, await owner.Command("on-disconnect shutdown"));

		owner.Disconnect();
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.True(process.HasExited);
		Assert.False(device.Qemu.IsRunning);
		using var released = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
		Assert.Equal(512, released.Length);
	}

	[QemuFact]
	public void QemuReportsStoppedOnlyAfterReleasingImage()
	{
		var executable = QemuDevice.FindExecutable(new DeviceConfig { Platform = "x64" });

		using var fixture = new Fixture();

		// Extra guest memory lengthens process teardown, widening the window being tested.
		var device = fixture.Host.Devices.Register(new DeviceConfig
		{
			Name = "qemu", Mac = "52-54-00-aa-00-01", Kind = "virtual-qemu", Platform = "x64", QemuExe = executable, QemuMemory = "2048",
		});
		var path = Path.Combine(fixture.Root, "boot.img");
		File.WriteAllBytes(path, new byte[512]);
		device.Qemu = new QemuDevice(device);
		device.Qemu.Start(fixture.Host, path, Path.Combine(fixture.Root, "qemu-serial.log"));
		Thread.Sleep(500);

		using var process = System.Diagnostics.Process.GetProcessById(device.Qemu.Pid);
		process.Kill();
		Assert.True(SpinWait.SpinUntil(() => !device.Qemu.IsRunning, TimeSpan.FromSeconds(10)));

		using var released = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
	}

	[Theory]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	[InlineData(false, true, true)]
	[InlineData(false, false, true)]
	public async Task DisconnectShutdownRequestsGuestComplianceOrFallsBackToPowerOff(bool acknowledge, bool disconnect, bool expectPowerOff)
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var owner = fixture.Connect();
		Assert.Equal(new[] { "OK selected=first" }, await owner.Command("select first"));
		Assert.Equal(new[] { "OK device=first on-disconnect=shutdown" }, await owner.Command("on-disconnect shutdown"));
		var run = fixture.Run(device, owner.Session);
		fixture.Host.Talkback.Register(run);
		var requests = new ConcurrentQueue<string>();
		Assert.True(fixture.Host.Talkback.TryClaimTcp(run.Token, bytes =>
		{
			requests.Enqueue(Encoding.UTF8.GetString(bytes));
			if (acknowledge)
			{
				fixture.Host.Talkback.FeedTcp(run, Encoding.ASCII.GetBytes("shutdown.accep"));
				fixture.Host.Talkback.FeedTcp(run, Encoding.ASCII.GetBytes("ted\n"));
			}

			if (disconnect)
				fixture.Host.Talkback.ReleaseTcp(run);
		}, out _));

		owner.Disconnect();
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Equal(new[] { "shutdown\n" }, requests.ToArray());
		Assert.Equal(expectPowerOff ? 1 : 0, power.Requests.Count);
		if (expectPowerOff)
			Assert.Equal("{\"device\":\"first\"}", Assert.Single(power.Requests));

		Assert.Equal("off", device.LastPowerAction);
		Assert.True(run.Aborted);
		Assert.True(run.Finished);
		Assert.True(run.FinishTask.IsCompletedSuccessfully);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
		Assert.Null(device.ActiveRun);
	}

	[Fact]
	public async Task RuntimePoliciesAreNotPersistedAcrossRestart()
	{
		using var fixture = new Fixture();
		var device = fixture.Host.Devices.Register(new DeviceConfig
		{
			Name = "first", Mac = "52-54-00-aa-00-01", Kind = "virtual-qemu", Platform = "x64",
		});
		using (var client = fixture.Connect())
		{
			Assert.Equal(new[] { "OK device=first on-disconnect=shutdown" }, await client.Command("on-disconnect device=first shutdown"));
			await fixture.Arm(client, "power device=first off 60", "OK device=first off-in=60");
			Assert.DoesNotContain("on-disconnect", File.ReadAllText(device.DeviceFilePath));
			Assert.DoesNotContain("off-in", File.ReadAllText(device.DeviceFilePath));
			fixture.Host.Dispose();
		}

		fixture.Restart();
		var reloaded = fixture.Host.Devices.Find("first");
		Assert.NotNull(reloaded);
		Assert.Null(reloaded.OffInSeconds);
		Assert.Equal("keep", reloaded.OnDisconnectPolicy);
		fixture.Clock.Advance(TimeSpan.FromSeconds(120));
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Null(reloaded.OffInSeconds);
		Assert.Equal("keep", reloaded.OnDisconnectPolicy);
	}

	[Fact]
	public async Task SharedSwitchBlockedAtExpiryClearsCountdownAndLogsSkip()
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var first = fixture.Device("first", "00-11-22-33-44-01", power.Url, true);
		var second = fixture.Device("second", "00-11-22-33-44-02", power.Url, true);
		using var owner = fixture.Connect();
		using var other = fixture.Connect();
		await fixture.Arm(owner, "power device=first off 3", "OK device=first off-in=3");
		fixture.Run(second, other.Session);

		fixture.Clock.Advance(TimeSpan.FromSeconds(3));
		await Eventually(() => fixture.Host.Log.Tail(100).Any(line => line.Contains("first") && (line.Contains("power-busy") || line.Contains("skip", StringComparison.OrdinalIgnoreCase))));
		await sockets.RunAsync("device power actions", token => fixture.Host.WaitForDeviceActionsAsync().WaitAsync(token));
		Assert.Null(first.OffInSeconds);
		Assert.Empty(power.Requests);
	}

	[Theory]
	[InlineData("power device=first off banana")]
	[InlineData("power device=first off -1")]
	[InlineData("power device=first off 999999999999999999999")]
	[InlineData("power device=first off 3 extra")]
	[InlineData("power device=all,first off 3")]
	[InlineData("power device=all off banana")]
	[InlineData("on-disconnect device=all,first shutdown")]
	[InlineData("on-disconnect device=all invalid")]
	[InlineData("on-disconnect device=first")]
	[InlineData("on-disconnect device=first invalid")]
	[InlineData("on-disconnect device=first keep shutdown")]
	public async Task MalformedParametersDoNotChangeRuntimeState(string command)
	{
		await using var power = new PowerWebhook(sockets);
		using var fixture = new Fixture();
		var device = fixture.Device("first", "00-11-22-33-44-01", power.Url);
		using var client = fixture.Connect();
		Assert.StartsWith("ERR ", (await client.Command(command))[^1]);
		Assert.Null(device.OffInSeconds);
		Assert.Equal("keep", device.OnDisconnectPolicy);
		Assert.Empty(power.Requests);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WebhookDisposalJoinsIdlePump(bool sendRequest)
	{
		var power = new PowerWebhook(sockets);
		await using (power)
		{
			if (sendRequest)
			{
				using var client = new HttpClient();
				using var payload = new StringContent("test power request");
				using var response = await sockets.RunAsync("webhook request", token => client.PostAsync(power.Url, payload, token));
				Assert.Equal(HttpStatusCode.OK, response.StatusCode);
				Assert.Equal("test power request", Assert.Single(power.Requests));
			}

			Assert.False(power.Completion.IsCompleted);
		}

		Assert.True(power.Completion.IsCompletedSuccessfully);
	}

	[Fact]
	public async Task WebhookAcceptsRepeatedUtf8Requests()
	{
		await using var power = new PowerWebhook(sockets);
		using var client = new HttpClient();
		var messages = new[] { "first", "caf\u00e9" };

		foreach (var message in messages)
		{
			using var payload = new StringContent(message, Encoding.UTF8);
			using var response = await sockets.RunAsync("webhook request", token => client.PostAsync(power.Url, payload, token));
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}

		Assert.Equal(messages, power.Requests.ToArray());
	}

	[Fact]
	public async Task WebhookDisposalInterruptsIncompleteRequest()
	{
		var power = new PowerWebhook(sockets);
		using var client = new TcpClient();
		var address = new Uri(power.Url);

		try
		{
			await sockets.ConnectAsync(client, new IPEndPoint(IPAddress.Loopback, address.Port));
			var request = $"POST {address.AbsolutePath} HTTP/1.1\r\nHost: {address.Authority}\r\nContent-Length: 100\r\n\r\npartial";
			await sockets.RunAsync("partial webhook request", token => client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(request), token).AsTask());
			await sockets.RunAsync("webhook request started", token => power.RequestStarted.WaitAsync(token));
			Assert.False(power.Completion.IsCompleted);
		}
		finally
		{
			await power.DisposeAsync();
		}

		Assert.True(power.Completion.IsCompletedSuccessfully);
		Assert.Empty(power.Requests);
	}

	private static async Task Eventually(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(5);
		while (!condition())
		{
			Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for device action.");
			await Task.Delay(10);
		}
	}

	private sealed class Fixture : IDisposable
	{
		public string Root { get; } = Path.Combine(Path.GetTempPath(), "lab-power-policy-tests-" + Guid.NewGuid().ToString("N"));
		public TestClock Clock { get; } = new TestClock();
		public LabHost Host { get; private set; }

		public Fixture() => Restart();

		public void Restart()
		{
			Host = LabHost.Start(new LabOptions(Root, 0, null, null, true));
			Host.PowerClock = Clock;
			Host.ShutdownTimeoutSeconds = 1;
		}

		public Device Device(string name, string mac, string webhook, bool shared = false) => Host.Devices.Register(new DeviceConfig
		{
			Name = name, Mac = mac, Kind = "physical", Platform = "x64", Power = "plug",
			PowerDevice = shared ? "shared" : name, PowerShared = shared,
			PowerWebhookOn = webhook, PowerWebhookOff = webhook,
		});

		public Connection Connect() => new Connection(Host);

		public async Task Arm(Connection client, string command, string expected)
		{
			var previous = Clock.Created;
			Assert.Equal(new[] { expected }, await client.Command(command));
			await Eventually(() => Clock.Created > previous);
		}

		public Run Run(Device device, Session owner)
		{
			Directory.CreateDirectory(device.ImageFolder);
			File.WriteAllBytes(Path.Combine(device.ImageFolder, "boot.img"), new byte[512]);
			new ImageManifest("Test", "x64", "Raw", "1", "image", "boot.img", Array.Empty<ImageManifest.FileEntry>())
				.Save(Path.Combine(device.ImageFolder, "manifest.txt"));
			var folder = Path.Combine(device.Folder, "runs", "1");
			Directory.CreateDirectory(folder);
			File.WriteAllText(Path.Combine(folder, "serial.log"), "");
			var run = new Run
			{
				Id = "1", Token = Host.TokenFor(1), Device = device, Owner = owner,
				Folder = folder, Started = DateTimeOffset.Now, Physical = true, Image = DeviceImage.Load(device.Folder),
			};
			device.ActiveRun = run;
			device.LastPowerAction = "on";
			return run;
		}

		public void Dispose()
		{
			try { Host.Dispose(); }
			finally { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
		}
	}

	private sealed class Connection : IDisposable
	{
		private readonly Stream stream;
		private readonly StreamReader reader;
		private readonly StreamWriter writer;
		private bool disconnected;
		public Session Session { get; }

		public Connection(LabHost host)
		{
			stream = host.CreateLocalSession(out var session);
			Session = session;
			reader = new StreamReader(stream, leaveOpen: true);
			writer = new StreamWriter(stream, leaveOpen: true) { AutoFlush = true };
			Assert.StartsWith("* lab ready", reader.ReadLine());
		}

		public async Task<string[]> Command(string command)
		{
			await writer.WriteLineAsync(command);
			var lines = new List<string>();
			while (true)
			{
				var line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
				Assert.NotNull(line);
				if (line.StartsWith("*"))
					continue;

				lines.Add(line);
				if (line.StartsWith("OK") || line.StartsWith("ERR"))
					return lines.ToArray();
			}
		}

		public void Disconnect()
		{
			if (disconnected)
				return;
			disconnected = true;
			Session.Dispose();
		}

		public void Dispose()
		{
			Disconnect();
			writer.Dispose();
			reader.Dispose();
			stream.Dispose();
		}
	}

	private sealed class PowerWebhook : IAsyncDisposable
	{
		private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
		private readonly Task pump;
		private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
		private readonly TaskCompletionSource requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		public string Url { get; }
		public ConcurrentQueue<string> Requests { get; } = new ConcurrentQueue<string>();
		public Task Completion => pump;
		public Task RequestStarted => requestStarted.Task;

		public PowerWebhook(SocketTestSession sockets)
		{
			listener.Start();
			var port = ((IPEndPoint)listener.LocalEndpoint).Port;
			Url = $"http://127.0.0.1:{port}/power-{Guid.NewGuid():N}/";
			pump = Task.Factory.StartNew(Pump, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			sockets.Log($"[Test] Power webhook listening on port {port}.");
		}

		private void Pump()
		{
			try
			{
				while (true)
				{
					using var client = listener.AcceptTcpClient();
					using var registration = shutdown.Token.Register(client.Dispose);
					using var stream = client.GetStream();
					using var headers = new MemoryStream();
					var last = 0u;

					while (last != 0x0d0a0d0a)
					{
						var value = stream.ReadByte();

						if (value < 0 || headers.Length >= 32768)
							throw new IOException("Incomplete or oversized webhook request headers.");

						headers.WriteByte((byte)value);
						last = (last << 8) | (byte)value;
					}

					var lines = Encoding.ASCII.GetString(headers.ToArray()).Split("\r\n");
					var lengths = lines.Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).ToArray();

					if (lengths.Length != 1 || !int.TryParse(lengths[0][15..].Trim(), out var length) || length < 0 || length > 1048576)
						throw new IOException("Invalid webhook request content length.");

					requestStarted.TrySetResult();
					var body = new byte[length];
					stream.ReadExactly(body);
					Requests.Enqueue(Encoding.UTF8.GetString(body));
					stream.Write("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8);
				}
			}
			catch (Exception exception) when (shutdown.IsCancellationRequested
				&& exception is SocketException or ObjectDisposedException or InvalidOperationException or IOException)
			{
			}
		}

		public async ValueTask DisposeAsync()
		{
			shutdown.Cancel();
			listener.Stop();

			try
			{
				await pump.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
			}
			finally
			{
				shutdown.Dispose();
			}
		}
	}

	private sealed class TestClock : TimeProvider
	{
		private readonly object sync = new object();
		private readonly List<TestTimer> timers = new List<TestTimer>();
		private DateTimeOffset now = DateTimeOffset.UnixEpoch;
		private int created;
		public int Created { get { lock (sync) return created; } }
		public override long TimestampFrequency => TimeSpan.TicksPerSecond;
		public override long GetTimestamp() { lock (sync) return (now - DateTimeOffset.UnixEpoch).Ticks; }
		public override DateTimeOffset GetUtcNow() { lock (sync) return now; }

		public override ITimer CreateTimer(TimerCallback callback, object state, TimeSpan dueTime, TimeSpan period)
		{
			lock (sync)
			{
				var timer = new TestTimer(this, callback, state);
				timers.Add(timer);
				created++;
				timer.Change(dueTime, period);
				return timer;
			}
		}

		public void Advance(TimeSpan amount)
		{
			List<TestTimer> due;
			lock (sync)
			{
				now += amount;
				due = timers.Where(timer => timer.Due <= now).ToList();
				foreach (var timer in due)
					timer.Due = timer.Period > TimeSpan.Zero ? now + timer.Period : DateTimeOffset.MaxValue;
			}
			foreach (var timer in due)
				timer.Fire();
		}

		private sealed class TestTimer : ITimer
		{
			private readonly TestClock clock;
			private readonly TimerCallback callback;
			private readonly object state;
			private bool disposed;
			public DateTimeOffset Due { get; set; } = DateTimeOffset.MaxValue;
			public TimeSpan Period { get; private set; }

			public TestTimer(TestClock clock, TimerCallback callback, object state)
			{
				this.clock = clock;
				this.callback = callback;
				this.state = state;
			}

			public bool Change(TimeSpan dueTime, TimeSpan period)
			{
				lock (clock.sync)
				{
					if (disposed)
						return false;
					Period = period;
					Due = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : clock.now + dueTime;
					return true;
				}
			}

			public void Fire() => callback(state);

			public void Dispose()
			{
				lock (clock.sync)
				{
					disposed = true;
					clock.timers.Remove(this);
				}
			}

			public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
		}
	}
}
