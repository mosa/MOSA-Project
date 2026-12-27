// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using System.Text;
using Mosa.Utility.HardwareDebugger;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class TftpServerTests
{
	[Theory]
	[InlineData("bootcode.bin")]
	[InlineData("start.elf")]
	[InlineData("fixup.dat")]
	[InlineData("config.txt")]
	[InlineData("kernel7.img")]
	[InlineData("bcm2710-rpi-3-b-plus.dtb")]
	[InlineData("bcm2710-rpi-3-b.dtb")]
	public async Task ServesRaspberryPiFilesByTheirRootNames(string fileName)
	{
		var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"mosa-tftp-pi-{Guid.NewGuid():N}");
		Directory.CreateDirectory(root);
		var content = Encoding.ASCII.GetBytes($"content:{fileName}");
		File.WriteAllBytes(System.IO.Path.Combine(root, fileName), content);
		using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
		var port = ((IPEndPoint)probe.Client.LocalEndPoint).Port;
		probe.Dispose();

		using var cancellation = new CancellationTokenSource();
		var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var server = TftpServer.RunAsync(IPAddress.Loopback, port, root, message =>
		{
			if (message.StartsWith("[TFTP] Listening on ", StringComparison.Ordinal))
				ready.TrySetResult();
		}, cancellation.Token);
		try
		{
			var startup = await Task.WhenAny(ready.Task, server).WaitAsync(TimeSpan.FromSeconds(5));
			if (startup != ready.Task)
				await server;
			await ready.Task;

			using var client = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
			var request = Encoding.ASCII.GetBytes($"\0\u0001{fileName}\0octet\0");
			await client.SendAsync(request, new IPEndPoint(IPAddress.Loopback, port));
			var response = await client.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(new byte[] { 0, 3, 0, 1 }, response.Buffer[..4]);
			Assert.Equal(content, response.Buffer[4..]);
			await client.SendAsync(new byte[] { 0, 4, 0, 1 }, response.RemoteEndPoint);
		}
		finally
		{
			cancellation.Cancel();
			await server.WaitAsync(TimeSpan.FromSeconds(5));
			Directory.Delete(root, true);
		}
	}
}
