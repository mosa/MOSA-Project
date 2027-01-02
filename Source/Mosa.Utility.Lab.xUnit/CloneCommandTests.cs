// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public sealed class CloneCommandTests : IDisposable
{
	private const string SourceMac = "52-54-00-aa-00-01";

	private readonly string home = Path.GetFullPath(Path.Combine("bin", "MosaLab-" + Guid.NewGuid().ToString("N")));
	private readonly LabHost host;

	public CloneCommandTests()
	{
		host = LabHost.Start(new LabOptions(home, 0, null, null, true));
	}

	public void Dispose()
	{
		host.Dispose();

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

	private static async Task Register(Client client, string name, string mac, string kind)
	{
		var reply = await client.Command($"register name={name} mac={mac} kind={kind} platform=x86 qemu-memory=512");

		Assert.StartsWith("OK ", Assert.Single(reply));
	}

	private async Task<Client> Connect()
	{
		var tcp = new TcpClient();
		await tcp.ConnectAsync("127.0.0.1", host.BoundPort);
		var client = new Client(tcp);
		Assert.StartsWith("* lab ready", await client.ReadLine());
		return client;
	}

	private sealed class Client : IDisposable
	{
		private readonly TcpClient tcp;
		private readonly StreamReader reader;
		private readonly StreamWriter writer;

		public Client(TcpClient tcp)
		{
			this.tcp = tcp;
			reader = new StreamReader(tcp.GetStream());
			writer = new StreamWriter(tcp.GetStream()) { AutoFlush = true };
		}

		public Task<string> ReadLine() => reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));

		public async Task<string[]> Command(string line)
		{
			await writer.WriteLineAsync(line);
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
