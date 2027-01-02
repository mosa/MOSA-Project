// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using System.Text;
using Xunit;
using Xunit.Abstractions;
using Mosa.TestSupport;

namespace Mosa.Utility.Lab.xUnit;

public sealed class TeardownTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public TeardownTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine, TimeSpan.FromSeconds(60));

	public void Dispose() => sockets.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public async Task WebhookDisposalJoinsPumpAfterTestCancellation()
	{
		using var cancellation = new CancellationTokenSource();
		await using var session = new SocketTestSession(cancellation: cancellation.Token);
		var power = new PowerWebhook(session);
		cancellation.Cancel();

		power.Dispose();
		Assert.True(power.Completion.IsCompletedSuccessfully);
	}

	[Theory]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	[InlineData(false, true, true)]
	[InlineData(false, false, true)]
	public async Task PhysicalShutdownRequiresAcknowledgementAndCompliance(bool acknowledge, bool disconnect, bool expectPowerOff)
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		var device = fixture.Device(power.Url);
		var run = fixture.Run(device);
		fixture.Host.Talkback.Register(run);
		Assert.True(fixture.Host.Talkback.TryClaimTcp(run.Token, bytes =>
		{
			Assert.Equal("shutdown\n", Encoding.UTF8.GetString(bytes));
			if (acknowledge)
			{
				fixture.Host.Talkback.FeedTcp(run, Encoding.ASCII.GetBytes("shutdown.accep"));
				fixture.Host.Talkback.FeedTcp(run, Encoding.ASCII.GetBytes("ted\n"));
			}

			if (disconnect)
				fixture.Host.Talkback.ReleaseTcp(run);
		}, out _));

		fixture.Host.Dispose();

		Assert.Equal(expectPowerOff ? 1 : 0, power.Requests.Count);
		if (expectPowerOff)
			Assert.Equal("{\"device\":\"physical\"}", power.Requests.Single());

		Assert.Equal("off", device.LastPowerAction);
		Assert.True(run.Finished);
		Assert.True(run.FinishTask.IsCompletedSuccessfully);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
		Assert.Contains("ABORTED", File.ReadAllText(Path.Combine(run.Folder, "result.txt")));
		var notification = await sockets.RunAsync("console notification", token => fixture.Reader.ReadToEndAsync().WaitAsync(token));
		Assert.Single(notification.Split('\n'), line => line.Contains("result=ABORTED"));
		Assert.Null(device.ActiveRun);
	}

	[Theory]
	[InlineData(true, true, true)]
	[InlineData(false, true, false)]
	[InlineData(true, false, false)]
	public async Task ShutdownComplianceIsCheckedAfterPollingResumesPastTheDeadline(bool acknowledge, bool disconnect, bool expected)
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		var device = fixture.Device(power.Url);
		var run = fixture.Run(device);
		fixture.Host.Talkback.Register(run);
		Assert.True(fixture.Host.Talkback.TryClaimTcp(run.Token, _ => { }, out _));
		run.GuestShutdownAcknowledged = acknowledge;

		if (disconnect)
			fixture.Host.Talkback.ReleaseTcp(run);

		Assert.Equal(expected, await fixture.Host.WaitGuestShutdownAsync(device, 1, new DelayedPollingClock()));
		run.GuestShutdownAcknowledged = false;
		fixture.Host.Dispose();
	}

	private sealed class DelayedPollingClock : TimeProvider
	{
		private int reads;

		public override long TimestampFrequency => TimeSpan.TicksPerSecond;

		public override long GetTimestamp() => Interlocked.Increment(ref reads) <= 2 ? 0 : TimeSpan.FromSeconds(2).Ticks;
	}

	[Fact]
	public void IdlePhysicalDeviceIsNotPoweredOff()
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		fixture.Device(power.Url);
		fixture.Host.Dispose();
		Assert.Empty(power.Requests);
	}

	[Fact]
	public async Task FailedPowerOffStillFinalizesRunsAndReleasesAllPorts()
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets, 500);
		var failed = fixture.Device(power.Url);
		var run = fixture.Run(failed);
		var second = fixture.Host.Devices.Register(new DeviceConfig
		{
			Name = "second", Mac = "00-11-22-33-44-66", Kind = "physical", Platform = "x64",
			Power = "plug", PowerWebhookOn = power.Url, PowerWebhookOff = power.Url,
		});
		second.LastPowerAction = "on";
		var port = fixture.Host.BoundPort;

		var error = Assert.Throws<LabException>(fixture.Host.Dispose);
		Assert.Equal("teardown-incomplete", error.Code);
		Assert.Contains("physical", error.Message);
		Assert.Contains("second", error.Message);
		Assert.Equal(2, power.Requests.Count);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
		Assert.Contains("result=ABORTED", await fixture.Reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5)));
		Assert.Equal(fixture.Host.InstanceId, new LabHome(fixture.Root).LoadInstanceRecord()?.InstanceId);

		var tcp = new TcpListener(IPAddress.Loopback, port);
		tcp.Start();
		tcp.Stop();
		using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, port));
		fixture.Host.Dispose();
	}

	[Fact]
	public void FailedGuestTransportFallsBackToPowerOff()
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		var device = fixture.Device(power.Url);
		var run = fixture.Run(device);
		fixture.Host.Talkback.Register(run);
		fixture.Host.Talkback.TryClaimTcp(run.Token, _ => throw new IOException("guest gone"), out _);
		fixture.Host.Dispose();
		Assert.Single(power.Requests);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
	}

	[Fact]
	public async Task ConcurrentRunCompletionWritesOneTerminalNotification()
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		var device = fixture.Device(power.Url);
		var run = fixture.Run(device);
		fixture.Host.Talkback.Register(run);

		Parallel.Invoke(() => fixture.Host.AbortRun(run), () => fixture.Host.AbortRun(run));
		await run.FinishTask.WaitAsync(TimeSpan.FromSeconds(5));
		fixture.Host.Dispose();

		Assert.Single(power.Requests);
		var notification = await fixture.Reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5));
		Assert.Single(notification.Split('\n'), line => line.Contains("result=ABORTED"));
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
	}

	[Fact]
	public void UnexpectedGuestFailureIsSurfacedAfterCleanup()
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		var device = fixture.Device(power.Url);
		var run = fixture.Run(device);
		fixture.Host.Talkback.Register(run);
		fixture.Host.Talkback.TryClaimTcp(run.Token, _ => throw new InvalidOperationException("unexpected guest bug"), out _);

		var failure = Assert.Throws<LabException>(fixture.Host.Dispose);
		Assert.Equal("teardown-incomplete", failure.Code);
		Assert.Contains("unexpected guest bug", failure.Message);
		Assert.Empty(power.Requests);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
		Assert.NotNull(new LabHome(fixture.Root).LoadInstanceRecord());
	}

	[Fact]
	public async Task FailedSerialFlushStillPersistsAbortedRunAndNotifiesOwner()
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		var device = fixture.Device(power.Url);
		var run = fixture.Run(device);
		run.SerialLogStream = new FailingSerialLog(Path.Combine(run.Folder, "serial.log"));
		fixture.Host.Talkback.Register(run);

		var failure = Assert.Throws<LabException>(fixture.Host.Dispose);
		Assert.Equal("teardown-incomplete", failure.Code);
		Assert.Contains("serial flush failed", failure.Message);
		Assert.Contains("result=ABORTED", File.ReadAllText(Path.Combine(run.Folder, "run.txt")));
		Assert.Contains("ABORTED", File.ReadAllText(Path.Combine(run.Folder, "result.txt")));
		Assert.Contains("result=ABORTED", await fixture.Reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5)));
		Assert.Equal(fixture.Host.InstanceId, new LabHome(fixture.Root).LoadInstanceRecord()?.InstanceId);
	}

	[Fact]
	public async Task FireAndForgetFinalizationFailureIsLoggedAndRemainsAwaitable()
	{
		using var fixture = new Fixture();
		using var power = new PowerWebhook(sockets);
		var device = fixture.Device(power.Url);
		var run = fixture.Run(device);
		run.SerialLogStream = new FailingSerialLog(Path.Combine(run.Folder, "serial.log"));
		fixture.Host.Talkback.Register(run);

		fixture.Host.AbortRun(run);
		await Assert.ThrowsAsync<IOException>(() => run.FinishTask);
		Assert.Contains(fixture.Host.Log.Tail(10), line => line.Contains("finalization failed") && line.Contains("serial flush failed"));
		Assert.Throws<LabException>(fixture.Host.Dispose);
	}

	private sealed class FailingSerialLog : FileStream
	{
		public FailingSerialLog(string path) : base(path, FileMode.Open, FileAccess.Write, FileShare.Read)
		{
		}

		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);
			if (disposing)
				throw new IOException("serial flush failed");
		}
	}

	[Fact]
	public void UnixSocketFallbackHonorsPlatformPathLimit()
	{
		if (OperatingSystem.IsWindows())
			return;

		var shortPath = Path.Combine(Path.GetTempPath(), "m.sock");
		var longPath = Path.Combine(Path.GetTempPath(), new string('x', 200), "qemu-qmp.sock");
		Assert.True(QemuDevice.CanUseUnixSocket(shortPath));
		Assert.False(QemuDevice.CanUseUnixSocket(longPath));
	}

	[QemuFact]
	public void LabShutdownEndsRunningQemuProcess()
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

		fixture.Host.Dispose();
		Assert.True(process.HasExited);
	}

	[QemuFact]
	public void DisposingRunningQemuWaitsForProcessAndReleasesImage()
	{
		var executable = QemuDevice.FindExecutable(new DeviceConfig { Platform = "x64" });

		using var fixture = new Fixture();
		var device = fixture.Host.Devices.Register(new DeviceConfig
		{
			Name = "qemu", Mac = "52-54-00-aa-00-01", Kind = "virtual-qemu", Platform = "x64", QemuExe = executable,
		});
		var path = Path.Combine(fixture.Root, "boot.img");
		File.WriteAllBytes(path, new byte[512]);
		device.Qemu = new QemuDevice(device);
		device.Qemu.Start(fixture.Host, path, Path.Combine(fixture.Root, "qemu-serial.log"));
		using var process = System.Diagnostics.Process.GetProcessById(device.Qemu.Pid);
		Assert.False(process.HasExited);

		device.Qemu.Dispose();

		Assert.True(process.HasExited);
		using var image = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
		Assert.Equal(512, image.Length);
	}

	private sealed class Fixture : IDisposable
	{
		public string Root { get; } = Path.Combine(Path.GetTempPath(), "lab-teardown-tests-" + Guid.NewGuid().ToString("N"));
		public LabHost Host { get; }
		public StreamReader Reader { get; }
		private readonly Stream client;
		private readonly Session owner;

		public Fixture()
		{
			Host = LabHost.Start(new LabOptions(Root, 0, null, null, true));
			Host.ShutdownTimeoutSeconds = 1;
			client = Host.CreateLocalSession(out owner);
			Reader = new StreamReader(client);
			Assert.StartsWith("* lab ready", Reader.ReadLine());
		}

		public Device Device(string webhook) => Host.Devices.Register(new DeviceConfig
		{
			Name = "physical", Mac = "00-11-22-33-44-55", Kind = "physical", Platform = "x64",
			Power = "plug", PowerWebhookOn = webhook, PowerWebhookOff = webhook,
		});

		public Run Run(Device device)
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
			Host.Dispose();
			Reader.Dispose();
			client.Dispose();
			Directory.Delete(Root, true);
		}
	}

	private sealed class PowerWebhook : IDisposable
	{
		private readonly HttpListener listener;
		private readonly Task pump;
		private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
		public string Url { get; }
		public List<string> Requests { get; } = new List<string>();
		public Task Completion => pump;

		public PowerWebhook(SocketTestSession sockets, int status = 200)
		{
			// Another test can take the probed port before the listener does.
			for (var attempt = 0; listener == null; attempt++)
			{
				var port = new TcpListener(IPAddress.Loopback, 0);
				port.Start();
				Url = $"http://127.0.0.1:{((IPEndPoint)port.LocalEndpoint).Port}/power/";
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

			sockets.Log($"[Test] Power webhook listening on {Url}.");
			pump = PumpAsync(status);
		}

		private async Task PumpAsync(int status)
		{
			try
			{
				while (true)
				{
					var context = await listener.GetContextAsync().WaitAsync(shutdown.Token).ConfigureAwait(false);
					using var registration = shutdown.Token.Register(context.Response.Abort);
					using var reader = new StreamReader(context.Request.InputStream);
					Requests.Add(await reader.ReadToEndAsync(shutdown.Token).ConfigureAwait(false));
					context.Response.StatusCode = status;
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
