// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class StartupReadinessTests : IDisposable
{
	private readonly SocketTestSession session;

	public StartupReadinessTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	private static string CreateHome()
	{
		var home = Path.Combine(Path.GetTempPath(), "lab-startup-tests-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(home);
		return home;
	}

	[Fact]
	public async Task QueuedClientIsAcceptedOnlyAfterHomeScript()
	{
		var home = CreateHome();
		using var client = new TcpClient();

		try
		{
			File.WriteAllText(Path.Combine(home, "lab.script"), "register name=ready-vm kind=virtual-qemu platform=x86\n");
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true), listening =>
			{
				session.ConnectLabAsync(client, listening.BoundPort).GetAwaiter().GetResult();
				Assert.True(client.Connected);
				Assert.Empty(listening.Devices.Devices);
				Assert.Equal(0, client.Available);
				session.RunAsync("queued command send", token => client.GetStream().WriteAsync(System.Text.Encoding.UTF8.GetBytes("list devices\n"), token).AsTask()).GetAwaiter().GetResult();
			});

			using var reader = new StreamReader(client.GetStream());
			Assert.StartsWith("* lab ready", await session.ReadLineAsync(reader));
			Assert.Contains("ready-vm", await session.ReadLineAsync(reader));
			Assert.StartsWith("OK", await session.ReadLineAsync(reader));
			Assert.NotNull(host.Devices.Find("ready-vm"));
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ShutdownDuringSetupDoesNotAcceptClients(bool handedScript)
	{
		var home = CreateHome();
		using var client = new TcpClient();

		try
		{
			var script = Path.Combine(home, handedScript ? "setup.script" : "lab.script");
			File.WriteAllText(script, "shutdown\n");
			if (handedScript)
				File.WriteAllText(Path.Combine(home, "lab.script"), "register name=unexpected kind=virtual-qemu platform=x86\n");

			using var host = LabHost.Start(new LabOptions(home, 0, null, handedScript ? script : null, true), listening =>
				session.ConnectLabAsync(client, listening.BoundPort).GetAwaiter().GetResult());

			Assert.True(host.Completion.IsCompleted);
			Assert.Empty(host.Devices.Devices);
			Assert.Equal(0, client.Available);
			host.Dispose();
			Assert.Null(new LabHome(home).LoadInstanceRecord());

			var listener = new TcpListener(IPAddress.Loopback, host.BoundPort);
			listener.Start();
			listener.Stop();
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void StartupShutdownAlwaysCompletesBeforeReturning(bool handedScript)
	{
		for (var iteration = 0; iteration < 30; iteration++)
		{
			var home = CreateHome();

			try
			{
				var script = Path.Combine(home, handedScript ? "setup.script" : "lab.script");
				File.WriteAllText(script, "shutdown\n");

				if (handedScript)
					File.WriteAllText(Path.Combine(home, "lab.script"), "register name=unexpected kind=virtual-qemu platform=x86\n");

				using var host = LabHost.Start(new LabOptions(home, 0, null, handedScript ? script : null, true, NoTemplateLibrary: true));
				Assert.True(host.Completion.IsCompleted);
				Assert.Empty(host.Devices.Devices);
			}
			finally
			{
				Directory.Delete(home, true);
			}
		}
	}

	[Fact]
	public void StartupWithRegisteredPhysicalDeviceInitializesLabIpBeforePxe()
	{
		var home = CreateHome();
		var deviceFolder = new LabHome(home).DeviceFolder("00-11-22-33-44-55", "bench");
		Directory.CreateDirectory(deviceFolder);
		File.WriteAllText(Path.Combine(deviceFolder, "device.txt"), "name=bench\nmac=00-11-22-33-44-55\nkind=physical\nplatform=x64\n");

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true, NoTemplateLibrary: true));

			Assert.True(IPAddress.TryParse(host.LabIp, out var address));
			Assert.Equal(AddressFamily.InterNetwork, address.AddressFamily);
			Assert.Contains(host.Log.Tail(1000), line => line.Contains($"PXE services starting on {address} (ProxyDHCP 67/4011, TFTP 69)", StringComparison.Ordinal));
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void FailedStartupPreservesOtherLiveInstance()
	{
		var home = CreateHome();

		try
		{
			using var owner = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var record = File.ReadAllText(new LabHome(home).InstanceRecordPath);
			var failure = Assert.Throws<LabException>(() => LabHost.Start(new LabOptions(home, 0, null, null, true)));
			Assert.Equal("home-locked", failure.Code);
			Assert.Equal(record, File.ReadAllText(new LabHome(home).InstanceRecordPath));
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void FailedStartupReleasesOwnedRecordAndListener()
	{
		var home = CreateHome();
		var occupied = new TcpListener(IPAddress.Loopback, 0);
		occupied.Start();

		try
		{
			var port = ((IPEndPoint)occupied.LocalEndpoint).Port;
			Assert.Throws<SocketException>(() => LabHost.Start(new LabOptions(home, port, null, null, true)));
			Assert.Null(new LabHome(home).LoadInstanceRecord());
			occupied.Stop();
			using var host = LabHost.Start(new LabOptions(home, port, null, null, true));
			Assert.Equal(port, host.BoundPort);
		}
		finally
		{
			occupied.Stop();
			Directory.Delete(home, true);
		}
	}
}
