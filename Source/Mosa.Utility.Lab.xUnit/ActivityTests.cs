// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class ActivityTests : IDisposable
{
	private const string Set = "activity device=vm status=Debugging description=\"Why \\\"SchedulerInit\\\" crashed\"";
	private const string QuotedDescription = "\"Why \\\"SchedulerInit\\\" crashed\"";

	private readonly string home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
	private readonly LabHost host;

	private readonly SocketTestSession session;

	public ActivityTests(ITestOutputHelper output)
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

	[Fact]
	public async Task SetReportsEverywhereToEveryClientAndReplacesWholesale()
	{
		using var owner = await ConnectAndRegister();
		using var other = await Connect();

		Assert.Equal("OK device=vm activity=Debugging", (await owner.Command(Set))[^1]);
		Assert.Equal("Why \"SchedulerInit\" crashed", host.Devices.Find("vm").Activity.Description);

		var show = await other.Command("show device=vm");
		Assert.Contains("# device=vm activity=Debugging", show);
		Assert.Contains("# device=vm activity-description=" + QuotedDescription, show);
		Assert.EndsWith(" activity=Debugging", (await other.Command("list devices"))[0]);
		Assert.Contains("# device=vm state=leased power=off activity=Debugging activity-description=" + QuotedDescription, await other.Command("status"));

		Assert.Equal("OK device=vm activity=re-Building-2", (await owner.Command("activity device=vm status=re-Building-2"))[^1]);
		Assert.Contains("# device=vm state=leased power=off activity=re-Building-2", await other.Command("status"));
		Assert.DoesNotContain(await other.Command("show device=vm"), line => line.Contains("activity-description"));

		Assert.Equal("OK device=vm activity=none", (await owner.Command("activity device=vm clear"))[^1]);
		Assert.Equal("OK device=vm activity=none", (await owner.Command("activity device=vm clear"))[^1]);
		Assert.DoesNotContain(await other.Command("show device=vm"), line => line.Contains("activity"));
		Assert.DoesNotContain(await other.Command("list devices"), line => line.Contains("activity"));
		Assert.Contains("# device=vm state=leased power=off", await other.Command("status"));
	}

	[Fact]
	public async Task ErrorsFollowTheOrdinaryRules()
	{
		using var owner = await ConnectAndRegister();
		using var other = await Connect();
		await owner.Command(Set);

		Assert.StartsWith("ERR device-busy", (await other.Command("activity device=vm status=Testing"))[^1]);
		Assert.StartsWith("ERR device-busy", (await other.Command("activity device=vm clear"))[^1]);
		Assert.StartsWith("ERR no-target", (await other.Command("activity status=Testing"))[^1]);
		Assert.StartsWith("ERR no-target", (await other.Command("activity clear"))[^1]);
		Assert.StartsWith("ERR bad-value", (await owner.Command("activity device=vm status=\"two words\""))[^1]);
		Assert.StartsWith("ERR bad-value", (await owner.Command("activity device=vm status=under_score"))[^1]);
		Assert.StartsWith("ERR bad-value", (await owner.Command("activity device=vm status="))[^1]);
		Assert.StartsWith("ERR bad-command", (await owner.Command("activity device=vm"))[^1]);
		Assert.StartsWith("ERR bad-command", (await owner.Command("activity device=vm clear status=Testing"))[^1]);
		Assert.Equal("Debugging", host.Devices.Find("vm").Activity.Status);

		await owner.Command("select vm");
		Assert.Equal("OK device=vm activity=Testing", (await owner.Command("activity status=Testing"))[^1]);
	}

	[Fact]
	public async Task FollowSubscriberReceivesSetAndCleared()
	{
		using var owner = await ConnectAndRegister();
		using var follower = await Follow();

		var set = await owner.Command(Set);
		Assert.Contains("* device=vm activity status=Debugging description=" + QuotedDescription, set);
		Assert.Equal("* device=vm activity status=Debugging description=" + QuotedDescription, await follower.ReadLine());

		await owner.Command("activity device=vm status=Testing");
		Assert.Equal("* device=vm activity status=Testing", await follower.ReadLine());

		Assert.Contains("* device=vm activity=cleared", await owner.Command("activity device=vm clear"));
		Assert.Equal("* device=vm activity=cleared", await follower.ReadLine());
	}

	[Fact]
	public async Task OwnerDisconnectClears()
	{
		var owner = await ConnectAndRegister();
		using var follower = await Follow();
		await owner.Command(Set);
		await follower.ReadLine();

		owner.Dispose();

		Assert.Equal("* device=vm activity=cleared", await follower.ReadLine());
		Assert.Null(host.Devices.Find("vm").Activity);
	}

	[Fact]
	public async Task RunCompletionDoesNotClear()
	{
		using var owner = await ConnectAndRegister();
		await owner.Command(Set);
		var device = host.Devices.Find("vm");
		device.RunLeaseGracePeriod = TimeSpan.Zero;
		var run = new Run { Id = "test-run", Device = device, Owner = device.LeaseHolder };
		device.ActiveRun = run;
		run.Finished = true;
		device.CompleteRunLease(run);
		device.ActiveRun = null;

		Assert.Contains("# device=vm activity=Debugging", await owner.Command("show device=vm"));
	}

	[Fact]
	public async Task TeardownClears()
	{
		using var owner = await ConnectAndRegister();
		using var follower = await Follow();
		await owner.Command(Set);
		await follower.ReadLine();
		var device = host.Devices.Find("vm");

		host.Dispose();

		Assert.Equal("* device=vm activity=cleared", await follower.ReadLine());
		Assert.Null(device.Activity);
	}

	[Fact]
	public async Task LabClientSetsAndClears()
	{
		using var owner = await ConnectAndRegister();
		await owner.Command("disable device=vm");
		owner.Dispose();

		await session.RunAsync("lab client activity commands", token => Task.Run(() =>
		{
			using var client = new LabClient("127.0.0.1", host.BoundPort);
			using var other = new LabClient("127.0.0.1", host.BoundPort);

			// The disconnect that frees the first session's ownership is asynchronous.
			while (host.Devices.Find("vm").IsLeased)
			{
				token.ThrowIfCancellationRequested();
				Thread.Sleep(10);
			}


			client.SetActivity("vm", "Testing", "quoted \"text\" \\ here");
			Assert.Equal("Testing", other.Show("vm")["activity"]);
			Assert.Equal("quoted \"text\" \\ here", other.Show("vm")["activity-description"]);
			Assert.Equal("device-busy", Assert.Throws<LabException>(() => other.SetActivity("vm", "Testing")).Code);
			Assert.Equal("device-busy", Assert.Throws<LabException>(() => other.ClearActivity("vm")).Code);
			Assert.Equal("bad-value", Assert.Throws<LabException>(() => client.SetActivity("vm", "two words")).Code);
			Assert.Equal("bad-value", Assert.Throws<LabException>(() => client.SetActivity("vm", "Testing", "a\nshutdown")).Code);

			client.ClearActivity("vm");
			Assert.False(other.Show("vm").ContainsKey("activity"));
		}, token).WaitAsync(token));
	}

	private async Task<Connection> Connect()
	{
		var connection = await Connection.OpenAsync(session, host.BoundPort);
		Assert.StartsWith("* lab ready", await connection.ReadLine());
		return connection;
	}

	private async Task<Connection> ConnectAndRegister()
	{
		var connection = await Connect();
		Assert.StartsWith("OK", (await connection.Command("register name=vm kind=virtual-qemu platform=x86"))[^1]);
		return connection;
	}

	private async Task<Connection> Follow()
	{
		var connection = await Connect();
		Assert.StartsWith("OK", (await connection.Command("follow device=vm"))[^1]);
		return connection;
	}

	private sealed class Connection : IDisposable
	{
		private readonly SocketTestSession session;
		private readonly TcpClient client;
		private readonly StreamReader reader;
		private readonly StreamWriter writer;

		public static async Task<Connection> OpenAsync(SocketTestSession session, int port)
		{
			var client = new TcpClient();
			await session.ConnectLabAsync(client, port);
			return new Connection(session, client);
		}

		private Connection(SocketTestSession session, TcpClient client)
		{
			this.session = session;
			this.client = client;
			reader = new StreamReader(client.GetStream());
			writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
		}

		// Registry and lease events are not what these tests observe.
		public async Task<string> ReadLine()
		{
			while (true)
			{
				var line = await session.ReadLineAsync(reader);

				if (line == null || (!line.Contains(" device-changed ") && !line.EndsWith(" lease=granted")))
					return line;
			}
		}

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

		public void Dispose()
		{
			writer.Dispose();
			reader.Dispose();
			client.Dispose();
		}
	}
}
