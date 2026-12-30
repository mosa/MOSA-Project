// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class LabHostTests
{
	[Fact]
	public async Task StartCreatesHomeAndShutsDown()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));

			Assert.True(Directory.Exists(home));

			host.RequestShutdown("test");
			await host.Completion.WaitAsync(TimeSpan.FromSeconds(5));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData("shutdown")]
	[InlineData("quit")]
	[InlineData("exit")]
	public async Task LabShutdownCommandsNotifySessionsAndTeardown(string command)
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var port = host.BoundPort;
			using var requester = new System.Net.Sockets.TcpClient("127.0.0.1", port);
			using var observer = new System.Net.Sockets.TcpClient("127.0.0.1", port);
			using var reader = new StreamReader(requester.GetStream());
			using var writer = new StreamWriter(requester.GetStream()) { AutoFlush = true };
			using var observerReader = new StreamReader(observer.GetStream());
			Assert.StartsWith("* lab ready", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.StartsWith("* lab ready", await observerReader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));

			async Task<string> Command(string line)
			{
				await writer.WriteLineAsync(line);
				return await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
			}

			Assert.StartsWith("OK", await Command("register name=vm kind=virtual-qemu arch=x86"));
			Assert.Equal("OK selected=vm", await Command("select vm"));
			Assert.StartsWith("ERR unsupported", await Command("shutdown device=vm"));
			Assert.StartsWith("ERR bad-command", await Command(command + " unexpected"));
			Assert.False(host.Completion.IsCompleted);
			Assert.Equal("OK lab shutting-down", await Command(command));
			Assert.Equal("* lab shutting-down", await observerReader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			await host.Completion.WaitAsync(TimeSpan.FromSeconds(5));
			host.Dispose();
			Assert.Null(new LabHome(home).LoadInstanceRecord());

			var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
			listener.Start();
			listener.Stop();
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData("quit")]
	[InlineData("exit")]
	public async Task ShutdownAliasesRejectDeviceArguments(string command)
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = new System.Net.Sockets.TcpClient("127.0.0.1", host.BoundPort);
			using var reader = new StreamReader(client.GetStream());
			using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			Assert.StartsWith("* lab ready", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			await writer.WriteLineAsync(command + " device=vm");
			Assert.StartsWith("ERR bad-command", await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
			Assert.False(host.Completion.IsCompleted);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void ListeningCallbackRunsBeforeStartupScript()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(home);

		try
		{
			var script = Path.Combine(home, "setup.script");
			File.WriteAllText(script, "register name=vm kind=virtual-qemu arch=x86\n");
			var called = false;

			using var host = LabHost.Start(new LabOptions(home, 0, null, script, true), listening =>
			{
				using var client = new System.Net.Sockets.TcpClient("127.0.0.1", listening.BoundPort);
				Assert.True(client.Connected);
				Assert.Empty(listening.Devices.Devices);
				called = true;
			});

			Assert.True(called);
			Assert.Equal(0, host.ScriptExitCode);
			Assert.NotNull(host.Devices.Find("vm"));
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}
}
