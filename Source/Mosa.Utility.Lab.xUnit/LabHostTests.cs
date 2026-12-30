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
