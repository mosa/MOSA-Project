// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class OwnershipTests : IDisposable
{
	private const string Mac = "52-54-00-aa-09-01";
	private const string Registration = "name=vm mac=" + Mac + " kind=virtual-qemu platform=x86";
	private const string Granted = "* device=vm lease=granted";

	private readonly string home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
	private readonly LabHost host;

	private readonly SocketTestSession session;

	public OwnershipTests(ITestOutputHelper output)
	{
		session = new SocketTestSession(output.WriteLine);
		host = LabHost.Start(new LabOptions(home, 0, null, null, true));
		session.Log($"[Test] Lab host listening on port {host.BoundPort}.");
	}

	public void Dispose()
	{
		host.Dispose();
		session.DisposeAsync().AsTask().GetAwaiter().GetResult();

		if (Directory.Exists(home))
			Directory.Delete(home, true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task MonitoringNeverClaims(bool owned)
	{
		using var owner = await Connect();
		using var monitor = await Connect();

		if (owned)
			await owner.Succeed("register " + Registration);
		else
			PreRegister("vm", Mac);

		var device = host.Devices.Find("vm");
		var holder = device.LeaseHolder;

		foreach (var command in new[] { "select vm", "follow device=vm", "serial device=vm mode=text", "show", "status", "list devices" })
			Assert.DoesNotContain(Granted, await monitor.Succeed(command));

		Assert.Same(holder, device.LeaseHolder);

		if (owned)
		{
			Assert.StartsWith("ERR device-busy", (await monitor.Command("boot-options a=1"))[^1]);
			Assert.StartsWith("ERR device-busy", (await monitor.Command("send hello"))[^1]);
			Assert.Same(holder, device.LeaseHolder);
		}

		await owner.Succeed("boot-options device=vm b=2");
	}

	[Fact]
	public async Task RegisteringClaimsUntilTheOwnerDisconnects()
	{
		var owner = await Connect();
		using var other = await Connect();

		Assert.Equal(Granted, (await owner.Succeed("register " + Registration))[0]);

		foreach (var command in new[]
		{
			"boot-options device=vm a=1",
			"register " + Registration + " -override",
			"register " + Registration + " if-missing=true",
			"unregister device=vm",
		})
			Assert.StartsWith("ERR device-busy", (await other.Command(command))[^1]);

		owner.Dispose();
		await WaitUntilFree("vm");

		Assert.Contains(Granted, await other.Succeed("register " + Registration + " if-missing=true"));
		await other.Succeed("register " + Registration + " -override");
		await other.Succeed("boot-options device=vm a=1");
		await other.Succeed("unregister device=vm");
	}

	[Fact]
	public async Task FirstMutatingUseClaimsAnUnownedDevice()
	{
		PreRegister("vm", Mac);
		using var first = await Connect();
		using var second = await Connect();

		var reply = await first.Succeed("boot-options device=vm a=1");

		Assert.Equal(Granted, reply[0]);
		Assert.DoesNotContain(Granted, await first.Succeed("boot-options device=vm a=2"));
		Assert.StartsWith("ERR device-busy", (await second.Command("boot-options device=vm b=1"))[^1]);
	}

	[Fact]
	public async Task SelectionAloneNeverClaims()
	{
		PreRegister("vm", Mac);
		using var selector = await Connect();
		using var other = await Connect();

		await selector.Succeed("select vm");
		await Task.Delay(TimeSpan.FromSeconds(1.5));

		Assert.Null(host.Devices.Find("vm").LeaseHolder);
		await other.Succeed("boot-options device=vm a=1");
		Assert.StartsWith("ERR device-busy", (await selector.Command("boot-options a=2"))[^1]);
	}

	[Fact]
	public async Task OwnershipDoesNotLapseAndNoEventCarriesAnExpiry()
	{
		using var owner = await Connect();
		using var other = await Connect();
		var lines = new List<string>(await owner.Succeed("register " + Registration));
		var device = host.Devices.Find("vm");
		var holder = device.LeaseHolder;

		device.LeaseClock = new LaterClock();
		await Task.Delay(TimeSpan.FromSeconds(1.5));

		Assert.Same(holder, device.LeaseHolder);
		Assert.StartsWith("ERR device-busy", (await other.Command("boot-options device=vm a=1"))[^1]);
		lines.AddRange(await owner.Succeed("boot-options device=vm a=2"));

		Assert.Single(lines, Granted);
		Assert.DoesNotContain(lines, line => line.Contains("expires=") || line.Contains("lapsed"));
	}

	[Fact]
	public async Task OwnerUnregistersItsOwnDeviceAndBulkUnregisterSkipsOthers()
	{
		PreRegister("unowned", "52-54-00-aa-09-02");
		using var owner = await Connect();
		using var other = await Connect();
		await owner.Succeed("register " + Registration);
		await owner.Succeed("register name=single kind=virtual-qemu platform=x86");
		await other.Succeed("register name=theirs kind=virtual-qemu platform=x86");

		await owner.Succeed("unregister device=single");
		var reply = await owner.Succeed("unregister virtual");

		Assert.Equal("OK unregistered=2", reply[^1]);
		Assert.Equal("theirs", Assert.Single(host.Devices.Devices).Name);
	}

	private void PreRegister(string name, string mac)
	{
		Assert.True(DeviceConfig.TryParse($"name={name}\nmac={mac}\nkind=virtual-qemu\nplatform=x86\n", out var config, out var error), error);
		host.Devices.Register(config);
	}

	private async Task WaitUntilFree(string name)
	{
		await session.RunAsync("ownership release after disconnect", async token =>
		{
			while (host.Devices.Find(name).IsLeased)
				await Task.Delay(20, token);
		});
	}

	private async Task<Client> Connect()
	{
		var client = await Client.OpenAsync(session, host.BoundPort);
		Assert.StartsWith("* lab ready", await client.ReadLine());
		return client;
	}

	private sealed class LaterClock : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow.AddHours(2);
	}

	private sealed class Client : IDisposable
	{
		private readonly SocketTestSession session;
		private readonly TcpClient client;
		private readonly StreamReader reader;
		private readonly StreamWriter writer;

		public static async Task<Client> OpenAsync(SocketTestSession session, int port)
		{
			var client = new TcpClient();
			await session.ConnectLabAsync(client, port);
			return new Client(session, client);
		}

		private Client(SocketTestSession session, TcpClient client)
		{
			this.session = session;
			this.client = client;
			reader = new StreamReader(client.GetStream());
			writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
		}

		public Task<string> ReadLine() => session.ReadLineAsync(reader);

		public async Task<List<string>> Command(string line)
		{
			await session.WriteLineAsync(writer, line);
			var lines = new List<string>();

			do
			{
				lines.Add(await ReadLine());
				Assert.NotNull(lines[^1]);
			}
			while (!lines[^1].StartsWith("OK") && !lines[^1].StartsWith("ERR"));

			return lines;
		}

		public async Task<List<string>> Succeed(string line)
		{
			var lines = await Command(line);
			Assert.StartsWith("OK", lines[^1]);
			return lines;
		}

		public void Dispose()
		{
			writer.Dispose();
			reader.Dispose();
			client.Dispose();
		}
	}
}
