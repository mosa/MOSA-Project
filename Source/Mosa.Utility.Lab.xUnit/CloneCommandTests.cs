// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class CloneCommandTests : IDisposable
{
	private const string SourceMac = "52-54-00-aa-00-01";

	private readonly string home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));
	private readonly LabHost host;

	private readonly SocketTestSession session;

	public CloneCommandTests(ITestOutputHelper output)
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
	public async Task VirtualCloneWithoutMacGetsANewQemuMac()
	{
		using var client = await Connect();
		await Register(client, "source", SourceMac, "virtual-qemu");
		var source = host.Devices.Find("source");

		Directory.CreateDirectory(Path.Combine(source.ImageFolder, "files"));
		File.WriteAllText(Path.Combine(source.ImageFolder, "files", "data.txt"), "filed");
		Directory.CreateDirectory(source.InstanceFolder);
		Directory.CreateDirectory(Path.Combine(source.Folder, "runs"));

		var reply = await client.Command("clone device=source name=copy");
		var clone = host.Devices.Find("copy");

		Assert.NotNull(clone);
		Assert.Equal($"OK device=copy mac={clone.Mac} cloned-from=source", Assert.Single(reply));
		Assert.StartsWith("52-54-00-", clone.Mac);
		Assert.NotEqual(SourceMac, clone.Mac);
		Assert.Equal($"{clone.Mac}-copy", Path.GetFileName(clone.Folder));
		Assert.Contains($"mac={clone.Mac}", File.ReadAllLines(clone.DeviceFilePath));
		Assert.DoesNotContain($"mac={SourceMac}", File.ReadAllLines(clone.DeviceFilePath));
		Assert.Equal(source.Config.Platform, clone.Config.Platform);
		Assert.Equal("512", clone.Config.QemuMemory);
		Assert.Equal("filed", File.ReadAllText(Path.Combine(clone.ImageFolder, "files", "data.txt")));
		Assert.False(Directory.Exists(clone.InstanceFolder));
		Assert.False(Directory.Exists(Path.Combine(clone.Folder, "runs")));
	}

	[Fact]
	public async Task RepeatedClonesHoldDistinctMacs()
	{
		using var client = await Connect();
		await Register(client, "source", SourceMac, "virtual-qemu");

		for (var i = 1; i <= 3; i++)
			Assert.StartsWith("OK ", Assert.Single(await client.Command($"clone device=source name=copy-{i}")));

		var macs = host.Devices.Devices.Select(device => device.Mac).ToArray();

		Assert.Equal(4, macs.Length);
		Assert.Equal(4, macs.Distinct().Count());
		Assert.All(macs, mac => Assert.StartsWith("52-54-00-", mac));
	}

	[Fact]
	public async Task ExplicitMacIsUsed()
	{
		using var client = await Connect();
		await Register(client, "source", SourceMac, "virtual-qemu");

		var reply = await client.Command("clone device=source name=copy mac=52:54:00:12:34:56");

		Assert.Equal("OK device=copy mac=52-54-00-12-34-56 cloned-from=source", Assert.Single(reply));
		Assert.Equal("52-54-00-12-34-56", host.Devices.Find("copy").Mac);
	}

	[Theory]
	[InlineData("clone device=source name=copy mac=" + SourceMac)]
	[InlineData("clone device=source name=source")]
	public async Task TakenMacOrNameCreatesNothing(string command)
	{
		using var client = await Connect();
		await Register(client, "source", SourceMac, "virtual-qemu");

		var reply = await client.Command(command);

		Assert.StartsWith("ERR already-registered ", Assert.Single(reply));
		Assert.Single(host.Devices.Devices);
		Assert.Single(Directory.GetDirectories(home), folder => MacAddress.HasMacPrefix(Path.GetFileName(folder)));
	}

	[Fact]
	public async Task PhysicalCloneRequiresMac()
	{
		using var client = await Connect();
		await Register(client, "source", "18-03-73-4b-8e-40", "physical");

		Assert.StartsWith("ERR bad-value ", Assert.Single(await client.Command("clone device=source name=copy")));
		Assert.Single(host.Devices.Devices);
		Assert.Equal("OK device=copy mac=18-03-73-4b-8e-41 cloned-from=source",
			Assert.Single(await client.Command("clone device=source name=copy mac=18-03-73-4b-8e-41")));
	}

	[Fact]
	public async Task CloneStartsUnownedAndLeavesSourceOwnership()
	{
		using var owner = await Connect();
		using var cloner = await Connect();
		await Register(owner, "source", SourceMac, "virtual-qemu");

		Assert.StartsWith("OK ", Assert.Single(await cloner.Command("clone device=source name=one")));
		Assert.StartsWith("OK ", Assert.Single(await cloner.Command("clone device=source name=two")));
		Assert.Null(host.Devices.Find("one").LeaseHolder);
		Assert.Equal("OK device=one unregistered", Assert.Single(await cloner.Command("unregister device=one")));
		Assert.StartsWith("OK ", Assert.Single(await owner.Command("disable device=two")));
		Assert.StartsWith("ERR device-busy ", Assert.Single(await cloner.Command("enable device=two")));
		Assert.StartsWith("ERR device-busy ", Assert.Single(await cloner.Command("disable device=source")));
	}

	[Fact]
	public async Task CloneIsIndependentOfItsSource()
	{
		using var client = await Connect();
		await Register(client, "source", SourceMac, "virtual-qemu");
		var source = host.Devices.Find("source");
		var sourceText = File.ReadAllText(source.DeviceFilePath);

		await client.Command("clone device=source name=copy");
		Assert.StartsWith("OK ", Assert.Single(await client.Command("config device=copy qemu-memory=1024")));

		Assert.Equal(sourceText, File.ReadAllText(source.DeviceFilePath));
		Assert.False(Directory.Exists(source.InstanceFolder));
	}

	[Fact]
	public async Task StagingACloneDoesNotTouchItsSource()
	{
		using var client = await Connect();
		await Register(client, "source", SourceMac, "virtual-qemu");
		var source = host.Devices.Find("source");
		var image = new byte[512];
		image[510] = 0x55;
		image[511] = 0xAA;
		var imagePath = Path.Combine(home, "boot.img");
		var manifestPath = Path.Combine(home, ImageManifest.FileName);
		File.WriteAllBytes(imagePath, image);
		new ImageManifest("BootTest", "x86", "Raw", "t1", "image", "boot.img", Array.Empty<ImageManifest.FileEntry>()).Save(manifestPath);
		Assert.StartsWith("OK ", (await client.Command($"file device=source image={Channel.Quote(imagePath)} manifest={Channel.Quote(manifestPath)}"))[^1]);
		var filed = Snapshot(source.Folder);

		await client.Command("clone device=source name=copy");
		var clone = host.Devices.Find("copy");
		var reply = await client.Command("stage device=copy");

		Assert.StartsWith("OK ", reply[^1]);
		Assert.True(Directory.Exists(clone.InstanceFolder));
		Assert.Equal(filed, Snapshot(source.Folder));

		static string[] Snapshot(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
			.Order()
			.Select(file => $"{file}:{Convert.ToBase64String(File.ReadAllBytes(file))}")
			.ToArray();
	}

	[Fact]
	public async Task CloningARunningDeviceLeavesItsRunAlone()
	{
		using var owner = await Connect();
		using var cloner = await Connect();
		await Register(owner, "source", SourceMac, "virtual-qemu");
		var source = host.Devices.Find("source");
		var run = new Run { Id = "7", Device = source, Owner = source.LeaseHolder };
		source.ActiveRun = run;

		Assert.StartsWith("OK ", Assert.Single(await cloner.Command("clone device=source name=copy")));
		Assert.Same(run, source.ActiveRun);
		Assert.Null(host.Devices.Find("copy").ActiveRun);

		source.ActiveRun = null;
	}

	[Fact]
	public async Task RegistryChangesAreAnnouncedToEverySession()
	{
		using var watcher = await Connect();
		using var client = await Connect();
		await Register(client, "source", SourceMac, "virtual-qemu");
		await client.Command("clone device=source name=copy");
		await client.Command("disable device=copy");
		await client.Command("enable device=copy");
		await client.Command("unregister device=copy");

		foreach (var expected in new[] { "source registered", "copy registered", "copy disabled", "copy enabled", "copy unregistered" })
		{
			var parts = expected.Split(' ');
			Assert.Equal($"* device={parts[0]} device-changed change={parts[1]}", await watcher.ReadLine());
		}
	}

	private static async Task Register(Client client, string name, string mac, string kind)
	{
		var reply = await client.Command($"register name={name} mac={mac} kind={kind} platform=x86 qemu-memory=512");

		Assert.StartsWith("OK ", Assert.Single(reply));
	}

	private async Task<Client> Connect()
	{
		var tcp = new TcpClient();
		await session.ConnectLabAsync(tcp, host.BoundPort);
		var client = new Client(session, tcp);
		Assert.StartsWith("* lab ready", await client.ReadLine());
		return client;
	}

	private sealed class Client : IDisposable
	{
		private readonly SocketTestSession session;
		private readonly TcpClient tcp;
		private readonly StreamReader reader;
		private readonly StreamWriter writer;

		public Client(SocketTestSession session, TcpClient tcp)
		{
			this.session = session;
			this.tcp = tcp;
			reader = new StreamReader(tcp.GetStream());
			writer = new StreamWriter(tcp.GetStream()) { AutoFlush = true };
		}

		public Task<string> ReadLine() => session.ReadLineAsync(reader);

		public async Task<string[]> Command(string line)
		{
			await session.WriteLineAsync(writer, line);
			var lines = new List<string>();

			while (true)
			{
				var reply = await ReadLine();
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
			writer.Dispose();
			reader.Dispose();
			tcp.Dispose();
		}
	}
}
