// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ProtocolTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendPreservesVerbatimTailOverTheWire(bool explicitTarget)
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		using var serial = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
		serial.Start();
		var serialPort = ((System.Net.IPEndPoint)serial.LocalEndpoint).Port;

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = new TcpClient();
			await client.ConnectAsync("127.0.0.1", host.BoundPort);
			using var reader = new StreamReader(client.GetStream());
			using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

			Assert.StartsWith("* lab ready", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			await writer.WriteLineAsync($"register device name=bench mac=00-11-22-33-44-55 kind=physical platform=x86 serial=tcp:127.0.0.1:{serialPort}");
			Assert.Equal("OK device=bench mac=00-11-22-33-44-55 registered", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));

			if (!explicitTarget)
			{
				await writer.WriteLineAsync("select bench");
				Assert.Equal("OK selected=bench", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			}

			const string Tail = "text=\"Bench #790\"  # literal device=other\\n";
			var expected = System.Text.Encoding.UTF8.GetBytes("text=\"Bench #790\"  # literal device=other\n");

			await writer.WriteLineAsync("send " + (explicitTarget ? "device=bench " : "") + Tail);
			using var peer = await serial.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
			var received = new byte[expected.Length];
			await peer.GetStream().ReadExactlyAsync(received).AsTask().WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(expected, received);
			Assert.Equal($"OK device=bench sent bytes={expected.Length}", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task RegisterSelectShowOverTheWire()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = new TcpClient();
			await client.ConnectAsync("127.0.0.1", host.BoundPort);

			var reader = new StreamReader(client.GetStream());
			var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

			var greeting = await reader.ReadLineAsync();
			Assert.StartsWith("* lab ready tool=Mosa.Tool.Lab", greeting);
			Assert.Contains("instance=" + host.InstanceId, greeting);

			async Task<string[]> Command(string line)
			{
				await writer.WriteLineAsync(line);
				var lines = new List<string>();

				while (true)
				{
					var reply = await reader.ReadLineAsync();
					Assert.NotNull(reply);
					lines.Add(reply);

					if (reply.StartsWith("OK") || reply.StartsWith("ERR"))
						return lines.ToArray();
				}
			}

			await writer.WriteLineAsync("# comment only \"unterminated");
			await writer.WriteLineAsync(" \t# another comment");
			Assert.StartsWith("OK local-time=", Assert.Single(await Command("clock # ignored \"unterminated")));
			Assert.Equal(new[] { "OK tool=Mosa.Tool.Lab version=" + LabHost.ToolVersion + " protocol=1" }, await Command("version"));
			Assert.Equal(new[] { "ERR no-target No target: select a device or pass device=<selector>." }, await Command("show"));
			Assert.StartsWith("ERR unknown-command", (await Command("delay 1s"))[0]);
			Assert.Equal(new[] { "OK device=fresh mac=52-54-00-aa-00-99 registered" }, await Command("register device name=fresh mac=52-54-00-aa-00-99 kind=virtual-qemu platform=x86 -override"));

			const string Registration = "register device name=qemu-a mac=52-54-00-aa-00-20 kind=virtual-qemu platform=x86 if-missing=true";
			Assert.Equal(new[] { "OK device=qemu-a mac=52-54-00-aa-00-20 registered" }, await Command(Registration));
			Assert.StartsWith("OK device=qemu-a updated", (await Command("config device=qemu-a qemu-memory=512M"))[0]);
			Assert.Equal(new[] { "OK device=qemu-a mac=52-54-00-aa-00-20 existing" }, await Command(Registration));
			Assert.Contains("# device=qemu-a qemu-memory=512M", await Command("show device=qemu-a"));
			Assert.Contains("# device=qemu-a platform=x86", await Command("show device=qemu-a"));
			Assert.StartsWith("OK device=qemu-a updated", (await Command("config device=qemu-a platform=x64"))[0]);
			var configured = await Command("show device=qemu-a");
			Assert.Contains("# device=qemu-a platform=x64", configured);
			Assert.DoesNotContain(configured, line => line.Contains(" arch="));
			Assert.Equal("x64", host.Devices.Find("qemu-a").Config.Platform);
			Assert.StartsWith("ERR unknown-key", (await Command("config device=qemu-a arch=x86"))[0]);
			Assert.Equal("x64", host.Devices.Find("qemu-a").Config.Platform);
			Assert.StartsWith("OK device=qemu-a updated", (await Command("config device=qemu-a platform=x86"))[0]);
			Assert.StartsWith("ERR already-registered", (await Command("register name=other mac=52-54-00-aa-00-20 kind=virtual-qemu platform=x86 if-missing=true"))[0]);
			Assert.StartsWith("ERR already-registered", (await Command("register name=qemu-a mac=52-54-00-aa-00-21 kind=virtual-qemu platform=x86 if-missing=true"))[0]);
			Assert.StartsWith("ERR already-registered", (await Command("register name=qemu-a mac=52-54-00-aa-00-20 kind=virtual-qemu platform=x64 if-missing=true"))[0]);
			Assert.StartsWith("ERR already-registered", (await Command("register name=qemu-a mac=52-54-00-aa-00-20 kind=virtual-qemu platform=x86"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command("register name=qemu-b kind=virtual-qemu platform=x86 if-missing=true"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command("register name=qemu-b mac=52-54-00-aa-00-21 kind=virtual-qemu platform=x86 if-missing=maybe"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command("register name=qemu-b mac=52-54-00-aa-00-21 kind=virtual-qemu platform=x86 qemu-memory=512M if-missing=true"))[0]);

			var registered = await Command("register device kind=virtual-qemu name=qemu-t platform=x64");
			Assert.Single(registered);
			Assert.StartsWith("OK device=qemu-t mac=52-54-00-", registered[0]);

			Assert.Equal(new[] { "OK selected=qemu-t" }, await Command("select qemu-t"));

			var shown = await Command("show");
			Assert.Contains(shown, line => line == "# device=qemu-t kind=virtual-qemu");
			Assert.Equal($"OK device=qemu-t keys={shown.Length - 1}", shown[^1]);

			var unknownImage = await Command("run");
			Assert.StartsWith("ERR unknown-image", unknownImage[0]);
			Assert.StartsWith("ERR bad-value", (await Command("file"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command("file image=a kernel=b"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command("file kernel=a manifest=b"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command("file kernel=missing.bin"))[0]);

			const string Options = "virtio-dma=identity,windowsdisplay=virtio  wallpaper=mosa";

			Assert.Equal(new[] { $"OK device=qemu-t options=\"{Options}\"" }, await Command($"boot-options {Options}"));
			Assert.Contains($"# device=qemu-t options={Options}", await Command("show"));

			Assert.Equal(new[] { "OK device=qemu-t options=\"a=1\"" }, await Command("boot-options device=qemu-t a=1"));
			Assert.Contains("# device=qemu-t options=a=1", await Command("show"));

			Assert.Equal(new[] { "OK device=qemu-t options=\"\"" }, await Command("boot-options"));
			Assert.DoesNotContain(await Command("show"), line => line.Contains(" options="));

			Assert.StartsWith("OK device=Bench #790 updated", Assert.Single(await Command("config name=\"Bench #790\" # ignored")));
			Assert.Equal("Bench #790", host.Devices.Find("Bench #790").Name);
			Assert.StartsWith("OK device=mosa#2.bin updated", Assert.Single(await Command("config name=mosa#2.bin # ignored")));
			Assert.Equal("mosa#2.bin", host.Devices.Find("mosa#2.bin").Name);
			Assert.Equal(new[] { "OK device=mosa#2.bin options=\"a=1  # literal\"" }, await Command("boot-options device=mosa#2.bin a=1  # literal"));
			Assert.Equal("a=1  # literal", host.Devices.Find("mosa#2.bin").BootOptions);
			Assert.StartsWith("OK device=qemu-t updated", Assert.Single(await Command("config name=qemu-t")));

			const string Replacement = "register device name=qemu-a mac=52-54-00-aa-00-20 kind=virtual-qemu platform=x64 -override";
			Assert.Equal(new[] { "OK selected=qemu-a" }, await Command("select qemu-a"));
			Assert.StartsWith("OK device=qemu-a options=", (await Command("boot-options old=1"))[0]);

			var original = host.Devices.Find("qemu-a");
			var history = Path.Combine(original.Folder, "runs", "old-run.txt");
			Directory.CreateDirectory(Path.GetDirectoryName(history));
			File.WriteAllText(history, "old history");

			using var other = new TcpClient();
			await other.ConnectAsync("127.0.0.1", host.BoundPort);
			var otherReader = new StreamReader(other.GetStream());
			var otherWriter = new StreamWriter(other.GetStream()) { AutoFlush = true };
			Assert.StartsWith("* lab ready", await otherReader.ReadLineAsync());
			await otherWriter.WriteLineAsync("select qemu-a");
			Assert.Equal("OK selected=qemu-a", await otherReader.ReadLineAsync());
			await otherWriter.WriteLineAsync(Replacement);
			Assert.StartsWith("ERR device-busy", await otherReader.ReadLineAsync());

			Assert.StartsWith("ERR bad-value", (await Command("register device name=qemu-a kind=virtual-qemu -override"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command(Replacement + " if-missing=true"))[0]);
			Assert.StartsWith("ERR bad-value", (await Command("register name=qemu-a mac=52-54-00-aa-00-20 platform=invalid -override"))[0]);
			Assert.StartsWith("ERR already-registered", (await Command("register name=qemu-t mac=52-54-00-aa-00-20 -override"))[0]);
			Assert.True(File.Exists(history));
			Assert.Same(original, host.Devices.Find("qemu-a"));

			Assert.Equal(new[] { "OK device=qemu-a mac=52-54-00-aa-00-20 registered" }, await Command(Replacement));
			Assert.False(File.Exists(history));
			Assert.NotSame(original, host.Devices.Find("qemu-a"));
			Assert.Equal(new[] { "ERR no-target No target: select a device or pass device=<selector>." }, await Command("show"));
			await otherWriter.WriteLineAsync("show");
			Assert.StartsWith("ERR no-target", await otherReader.ReadLineAsync());
			var replaced = await Command("show device=qemu-a");
			Assert.Contains("# device=qemu-a platform=x64", replaced);
			Assert.DoesNotContain(replaced, line => line.Contains("qemu-memory=") || line.Contains(" options="));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}
}
