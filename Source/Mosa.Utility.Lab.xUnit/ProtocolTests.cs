// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ProtocolTests
{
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

			Assert.Equal(new[] { "OK tool=Mosa.Tool.Lab version=" + LabHost.ToolVersion + " protocol=1" }, await Command("version"));
			Assert.Equal(new[] { "ERR no-target No target: select a device or pass device=<selector>." }, await Command("show"));

			var registered = await Command("register device kind=virtual-qemu name=qemu-t arch=x64");
			Assert.Single(registered);
			Assert.StartsWith("OK device=qemu-t mac=52-54-00-", registered[0]);

			Assert.Equal(new[] { "OK selected=qemu-t" }, await Command("select qemu-t"));

			var shown = await Command("show");
			Assert.Contains(shown, line => line == "# device=qemu-t kind=virtual-qemu");
			Assert.Equal($"OK device=qemu-t keys={shown.Length - 1}", shown[^1]);

			var unknownImage = await Command("run");
			Assert.StartsWith("ERR unknown-image", unknownImage[0]);

			const string Options = "virtio-dma=identity,windowsdisplay=virtio  wallpaper=mosa";

			Assert.Equal(new[] { $"OK device=qemu-t options=\"{Options}\"" }, await Command($"boot-options {Options}"));
			Assert.Contains($"# device=qemu-t options={Options}", await Command("show"));

			Assert.Equal(new[] { "OK device=qemu-t options=\"a=1\"" }, await Command("boot-options device=qemu-t a=1"));
			Assert.Contains("# device=qemu-t options=a=1", await Command("show"));

			Assert.Equal(new[] { "OK device=qemu-t options=\"\"" }, await Command("boot-options"));
			Assert.DoesNotContain(await Command("show"), line => line.Contains(" options="));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}
}
