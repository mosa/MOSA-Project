// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class RegistryCommandTests : IDisposable
{
	private readonly SocketTestSession session;

	public RegistryCommandTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public async Task CategoryUnregisterRemovesOnlyIdleMatchingDevices()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = await Connect(host.BoundPort);
			using var other = await Connect(host.BoundPort);

			Assert.Equal("OK device=leased mac=52-54-00-aa-00-31 registered", (await other.Command("register name=leased mac=52-54-00-aa-00-31 kind=virtual-qemu platform=x86"))[^1]);
			Assert.Equal(new[] { "OK device=free mac=52-54-00-aa-00-32 registered" }, await client.Command("register name=free mac=52-54-00-aa-00-32 kind=virtual-qemu platform=x86"));
			Assert.Equal(new[] { "OK device=physical mac=18-03-73-4b-8e-32 registered" }, await client.Command("register name=physical mac=18-03-73-4b-8e-32 kind=physical platform=x64"));

			Assert.Equal(new[]
			{
				"# device=free unregistered",
				"OK unregistered=1",
			}, await client.Command("unregister virtual"));

			Assert.Null(host.Devices.Find("free"));
			Assert.NotNull(host.Devices.Find("leased"));
			Assert.NotNull(host.Devices.Find("physical"));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task HelpListsCleanupAndCategoryUnregisterWithoutQuitOrExit()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = await Connect(host.BoundPort);

			var help = await client.Command("help");

			Assert.Contains("# unregister [device=<sel>] | unregister all|virtual|qemu|physical  remove idle devices", help);
			Assert.Contains("# cleanup                         remove unregistered device folders", help);
			Assert.Contains("# shutdown                        shut the lab down", help);
			Assert.DoesNotContain(help, line => line.Contains("quit") || line.Contains("exit"));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task CleanupDeletesOnlyUnregisteredDeviceFolders()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = await Connect(host.BoundPort);
			Assert.Equal(new[] { "OK device=registered mac=18-03-73-4b-8e-33 registered" }, await client.Command("register name=registered mac=18-03-73-4b-8e-33 kind=physical platform=x64"));

			var orphan = Path.Combine(home, "18-03-73-4b-8e-34-orphan");
			Directory.CreateDirectory(orphan);
			File.WriteAllText(Path.Combine(orphan, "partial.txt"), "partial registration");
			var unrelated = Path.Combine(home, "notes");
			Directory.CreateDirectory(unrelated);

			Assert.Equal(new[]
			{
				"# cleanup folder=18-03-73-4b-8e-34-orphan action=delete",
				"OK cleaned folders=1",
			}, await client.Command("cleanup"));

			Assert.False(Directory.Exists(orphan));
			Assert.True(Directory.Exists(host.Devices.Find("registered").Folder));
			Assert.True(Directory.Exists(unrelated));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void DisconnectReleasesSessionLeaseButActiveRunKeepsItsLease()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			Assert.True(DeviceConfig.TryParse("name=vm\nmac=52-54-00-aa-00-41\nkind=virtual-qemu\nplatform=x86\n", out var config, out var error), error);
			var device = host.Devices.Register(config);
			var owner = new Session(host, new MemoryStream(), new MemoryStream(), 1);
			using var other = new Session(host, new MemoryStream(), new MemoryStream(), 2);
			Assert.True(device.TryAcquireLease(owner, out _));

			device.ActiveRun = new Run { Id = "run-1", Device = device, Owner = owner };
			owner.Dispose();

			Assert.True(device.IsLeased);
			Assert.Same(owner, device.LeaseHolder);
			Assert.False(device.TryAcquireLease(other, out var busyDetail));
			Assert.Contains("run-1", busyDetail);

			device.ActiveRun = null;
			Assert.False(device.IsLeased);
			Assert.True(device.TryAcquireLease(other, out _));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TcpDisconnectImmediatelyReleasesSessionLease(bool byRegistration)
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var owner = await Connect(host.BoundPort);
			using var other = await Connect(host.BoundPort);
			DeviceConfig.TryParse("name=vm\nmac=52-54-00-aa-00-61\nkind=virtual-qemu\nplatform=x86\n", out var config, out _);

			if (!byRegistration)
				host.Devices.Register(config);

			Assert.StartsWith("OK", (await owner.Command(byRegistration ? "register name=vm kind=virtual-qemu platform=x86" : "boot-options device=vm test=1"))[^1]);
			var device = host.Devices.Find("vm");
			var session = device.LeaseHolder;
			Assert.NotNull(session);
			Assert.StartsWith("ERR device-busy", (await other.Command("boot-options device=vm blocked=1"))[^1]);

			owner.Client.Client.Shutdown(SocketShutdown.Send);
			Assert.Null(await this.session.ReadLineAsync(owner.Reader));

			Assert.Null(session.Selected);
			Assert.Null(device.LeaseHolder);
			Assert.False(device.IsLeased);
			Assert.Equal(new[] { "OK device=vm options=\"new=1\"" }, await other.Command("boot-options device=vm new=1"));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData("unregister all")]
	[InlineData("unregister device=vm")]
	public async Task UnregisterForgetsDeviceSelectionAndFollowing(string command)
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = await Connect(host.BoundPort);
			Assert.StartsWith("OK", (await client.Command("register name=vm kind=virtual-qemu platform=x86"))[^1]);
			Assert.Equal(new[] { "OK selected=vm" }, await client.Command("select vm"));
			Assert.StartsWith("OK", (await client.Command("follow device=vm"))[^1]);
			var device = host.Devices.Find("vm");
			var session = device.LeaseHolder;
			Assert.True(session.IsFollowing(device));

			Assert.StartsWith("OK", (await client.Command(command))[^1]);

			Assert.Null(host.Devices.Find("vm"));
			Assert.Null(session.Selected);
			Assert.False(session.IsFollowing(device));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData("run")]
	[InlineData("grace")]
	public async Task UnregisterRejectsAnotherSessionsRunLease(string leaseKind)
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = await Connect(host.BoundPort);
			using var other = await Connect(host.BoundPort);
			Assert.StartsWith("OK", (await client.Command("register name=vm kind=virtual-qemu platform=x86"))[^1]);
			var device = host.Devices.Find("vm");
			var owner = device.LeaseHolder;
			var clock = new LeaseTestClock();
			device.LeaseClock = clock;
			device.ActiveRun = new Run { Id = "test-run", Device = device, Owner = owner };

			if (leaseKind == "grace")
			{
				device.ActiveRun.Finished = true;
				device.CompleteRunLease(device.ActiveRun);
				device.ActiveRun = null;
				device.ReleaseLease(owner);
			}

			Assert.StartsWith("ERR device-busy", (await other.Command("unregister device=vm"))[^1]);
			Assert.Same(device, host.Devices.Find("vm"));
			Assert.True(File.Exists(device.DeviceFilePath));

			device.ActiveRun = null;
			device.ReleaseLease(owner);
			clock.Advance(device.RunLeaseGracePeriod);

			Assert.Equal("OK device=vm unregistered", (await other.Command("unregister device=vm"))[^1]);
			Assert.Null(host.Devices.Find("vm"));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task CategoryUnregisterCannotRemoveConcurrentlyAcquiredLease()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var owner = new Session(host, new MemoryStream(), new MemoryStream(), 1);
			using var other = new Session(host, new MemoryStream(), new MemoryStream(), 2);
			Assert.True(DeviceConfig.TryParse("name=vm\nmac=52-54-00-aa-02-01\nkind=virtual-qemu\nplatform=x86\n", out var config, out var error), error);

			for (var i = 0; i < 50; i++)
			{
				var device = host.Devices.Register(config);
				using var start = new ManualResetEventSlim();
				var acquire = Task.Run(() =>
				{
					start.Wait();
					return device.TryAcquireLease(owner, out _);
				});
				var unregister = Task.Run(() =>
				{
					start.Wait();
					return host.Devices.UnregisterCategory("all", other);
				});

				start.Set();
				await Task.WhenAll(acquire, unregister).WaitAsync(TimeSpan.FromSeconds(5));
				var acquired = await acquire;
				var removed = await unregister;

				if (acquired)
				{
					Assert.Empty(removed);
					Assert.Same(device, host.Devices.Find("vm"));
					Assert.True(File.Exists(device.DeviceFilePath));
					device.ReleaseLease(owner);
					Assert.True(host.Devices.TryUnregisterIdle(device, other));
				}
				else
				{
					Assert.Same(device, Assert.Single(removed));
					Assert.Null(host.Devices.Find("vm"));
					Assert.False(device.TryAcquireLease(owner, out _));
				}
			}
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task ConcurrentCleanupCannotDeleteNewlyRegisteredFolders()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));

			for (var i = 0; i < 50; i++)
			{
				Assert.True(DeviceConfig.TryParse($"name=vm-{i}\nmac=52-54-00-aa-01-{i:x2}\nkind=virtual-qemu\nplatform=x86\n", out var config, out var error), error);
				var folder = new LabHome(home).DeviceFolder(config.Mac, config.Name);
				Directory.CreateDirectory(folder);
				using var start = new ManualResetEventSlim();
				var registration = Task.Run(() =>
				{
					start.Wait();
					return host.Devices.Register(config);
				});
				var cleanup = Task.Run(() =>
				{
					start.Wait();
					return host.Devices.CleanupUnregisteredFolders();
				});

				start.Set();
				await Task.WhenAll(registration, cleanup).WaitAsync(TimeSpan.FromSeconds(5));
				var device = await registration;

				Assert.Same(device, host.Devices.Find(config.Name));
				Assert.True(File.Exists(device.DeviceFilePath));
			}

			Assert.Empty(host.Devices.CleanupUnregisteredFolders());
			Assert.Equal(50, host.Devices.Devices.Count);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void CompletedRunRetainsGraceLeaseAcrossDisconnect(bool disconnectBeforeCompletion)
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			Assert.True(DeviceConfig.TryParse("name=vm\nmac=52-54-00-aa-00-51\nkind=virtual-qemu\nplatform=x86\n", out var config, out var error), error);
			var device = host.Devices.Register(config);
			var clock = new LeaseTestClock();
			device.LeaseClock = clock;
			device.RunLeaseGracePeriod = TimeSpan.FromSeconds(5);
			using var owner = new Session(host, new MemoryStream(), new MemoryStream(), 1);
			using var other = new Session(host, new MemoryStream(), new MemoryStream(), 2);
			Assert.True(device.TryAcquireLease(owner, out _));
			var run = new Run { Id = "completed-run", Device = device, Owner = owner };
			device.ActiveRun = run;

			if (disconnectBeforeCompletion)
				owner.Dispose();

			run.Finished = true;
			device.CompleteRunLease(run);
			device.ActiveRun = null;

			if (!disconnectBeforeCompletion)
				owner.Dispose();

			Assert.True(device.IsLeased);
			Assert.Same(owner, device.LeaseHolder);
			Assert.False(device.TryAcquireLease(other, out var detail));
			Assert.Contains("completion grace", detail);
			Assert.Empty(host.Devices.UnregisterCategory("all", other));
			clock.Advance(TimeSpan.FromSeconds(4));
			Assert.True(device.IsLeased);

			clock.Advance(TimeSpan.FromSeconds(1));

			Assert.False(device.IsLeased);
			Assert.Null(device.LeaseHolder);
			Assert.True(device.TryAcquireLease(other, out _));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void FailedStartMarkedFinishedDoesNotGrantCompletionGrace()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			Assert.True(DeviceConfig.TryParse("name=vm\nmac=52-54-00-aa-03-01\nkind=virtual-qemu\nplatform=x86\n", out var config, out var error), error);
			var device = host.Devices.Register(config);
			using var owner = new Session(host, new MemoryStream(), new MemoryStream(), 1);
			using var other = new Session(host, new MemoryStream(), new MemoryStream(), 2);
			Assert.True(device.TryAcquireLease(owner, out _));
			device.ActiveRun = new Run { Id = "failed-start", Device = device, Owner = owner };

			device.ActiveRun.Finished = true;
			device.ActiveRun = null;
			owner.Dispose();

			Assert.False(device.IsLeased);
			Assert.Null(device.LeaseHolder);
			Assert.True(device.TryAcquireLease(other, out _));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void PhysicalSerialStartFailureDoesNotGrantRunGrace()
	{
		var home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			Assert.True(DeviceConfig.TryParse("name=physical\nmac=52-54-00-aa-03-02\nkind=physical\nplatform=x86\nserial=tcp:invalid\n", out var config, out var error), error);
			var device = host.Devices.Register(config);
			Directory.CreateDirectory(device.ImageFolder);
			File.WriteAllBytes(Path.Combine(device.ImageFolder, "kernel.bin"), new byte[] { 1 });
			File.WriteAllText(Path.Combine(device.ImageFolder, "manifest.txt"), "name=Test\nplatform=x86\nprofile=UP\nbuild=test\nform=loose\nartifact=kernel.bin\n");
			var image = DeviceImage.Load(device.Folder);
			using var owner = new Session(host, new MemoryStream(), new MemoryStream(), 1);
			using var other = new Session(host, new MemoryStream(), new MemoryStream(), 2);
			Assert.True(device.TryAcquireLease(owner, out _));

			var exception = Assert.Throws<LabException>(() => host.BeginRun(owner, device, "failed-start", "token", 30, null, null, image));
			Assert.Equal("bad-config", exception.Code);
			Assert.Null(device.ActiveRun);
			owner.Dispose();

			Assert.False(device.IsLeased);
			Assert.Null(device.LeaseHolder);
			Assert.True(device.TryAcquireLease(other, out _));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	private sealed class LeaseTestClock : TimeProvider
	{
		private DateTimeOffset now = DateTimeOffset.UtcNow;

		public override DateTimeOffset GetUtcNow() => now;

		public void Advance(TimeSpan duration) => now += duration;
	}

	private async Task<LabConnection> Connect(int port)
	{
		var client = new TcpClient();

		try
		{
			await session.ConnectLabAsync(client, port);
			var connection = new LabConnection(session, client);
			Assert.StartsWith("* lab ready", await session.ReadLineAsync(connection.Reader));
			return connection;
		}
		catch
		{
			client.Dispose();
			throw;
		}
	}

	private sealed class LabConnection : IDisposable
	{
		private readonly SocketTestSession session;

		public LabConnection(SocketTestSession session, TcpClient client)
		{
			this.session = session;
			Client = client;
			Reader = new StreamReader(client.GetStream());
			Writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
		}

		public TcpClient Client { get; }

		public StreamReader Reader { get; }

		private StreamWriter Writer { get; }

		public async Task<string[]> Command(string line)
		{
			await session.WriteLineAsync(Writer, line);
			var lines = new List<string>();

			while (true)
			{
				var reply = await session.ReadLineAsync(Reader);
				Assert.NotNull(reply);

				// Asynchronous events are not part of the reply.
				if (reply.StartsWith('*'))
					continue;

				lines.Add(reply);

				if (reply.StartsWith("OK") || reply.StartsWith("ERR"))
					return lines.ToArray();
			}
		}

		public void Dispose()
		{
			Writer.Dispose();
			Reader.Dispose();
			Client.Dispose();
		}
	}
}
