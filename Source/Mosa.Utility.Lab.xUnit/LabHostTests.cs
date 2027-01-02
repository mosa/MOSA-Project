// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class LabHostTests : IDisposable
{
	private readonly SocketTestSession session;

	public LabHostTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public void UdpPortIsReservedBeforeTcpBinds()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		var reservations = 0;

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true), null, PowerSwitchRegistry.Load, port =>
			{
				using var probe = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
					System.Net.Sockets.SocketType.Dgram, System.Net.Sockets.ProtocolType.Udp);
				probe.ExclusiveAddressUse = true;
				Assert.Throws<System.Net.Sockets.SocketException>(() => probe.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Any, port)));
				reservations++;
			});

			Assert.True(reservations > 0);
			Assert.Equal(host.BoundPort, new LabHome(home).LoadInstanceRecord().Port);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void EphemeralPortRetriesWhenTcpIsOccupied()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		var occupiedPorts = new List<System.Net.Sockets.TcpListener>();
		var selectedPorts = new List<int>();

		try
		{
			using (var host = LabHost.Start(new LabOptions(home, 0, null, null, true), null, PowerSwitchRegistry.Load, port =>
			{
				selectedPorts.Add(port);

				if (selectedPorts.Count <= 2)
				{
					var tcp = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
					tcp.Start();
					occupiedPorts.Add(tcp);
				}
			}))
			{
				Assert.True(selectedPorts.Count >= 3);
				Assert.Equal(selectedPorts[^1], host.BoundPort);
				Assert.DoesNotContain(host.BoundPort, selectedPorts.Take(2));
				Assert.Equal(host.BoundPort, new LabHome(home).LoadInstanceRecord().Port);

				// A connection can leave TIME_WAIT state that prevents immediate rebinding on Linux.
				using var probe = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork,
					System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
				probe.ExclusiveAddressUse = true;
				var error = Assert.Throws<System.Net.Sockets.SocketException>(() =>
					probe.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, host.BoundPort)));
				Assert.Equal(System.Net.Sockets.SocketError.AddressAlreadyInUse, error.SocketErrorCode);
			}

			foreach (var socket in occupiedPorts)
				socket.Stop();

			foreach (var port in selectedPorts)
			{
				var tcp = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
				tcp.Start();
				tcp.Stop();
				using var udp = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Any, port));
			}
		}
		finally
		{
			foreach (var socket in occupiedPorts)
				socket.Stop();

			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void FixedPortDoesNotRetryWhenUdpIsOccupied()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		using var occupied = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0));
		var port = ((System.Net.IPEndPoint)occupied.Client.LocalEndPoint).Port;
		var tcpAttempts = 0;

		try
		{
			var error = Assert.Throws<System.Net.Sockets.SocketException>(() => LabHost.Start(new LabOptions(home, port, null, null, true),
				null, PowerSwitchRegistry.Load, _ => tcpAttempts++));
			Assert.Equal(System.Net.Sockets.SocketError.AddressAlreadyInUse, error.SocketErrorCode);
			Assert.Null(new LabHome(home).LoadInstanceRecord());
			Assert.Equal(0, tcpAttempts);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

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
	public void RestartRecreatesTheSingleLabLog()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		var logPath = Path.Combine(home, "lab.log");

		try
		{
			string firstId;

			using (var first = LabHost.Start(new LabOptions(home, 0, null, null, true)))
			{
				firstId = first.InstanceId;
				first.Log.Write("test", "first-service-marker");
			}

			Assert.Contains("first-service-marker", File.ReadAllText(logPath));

			string secondId;

			using (var second = LabHost.Start(new LabOptions(home, 0, null, null, true)))
				secondId = second.InstanceId;

			var text = File.ReadAllText(logPath);
			Assert.DoesNotContain("first-service-marker", text);
			Assert.DoesNotContain($"instance {firstId} started", text);
			Assert.Contains($"instance {secondId} started", text);
			Assert.Equal(logPath, Assert.Single(Directory.GetFiles(home, "*.log")));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void RefusedStartLeavesTheOwnersLabLogIntact()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		var logPath = Path.Combine(home, "lab.log");

		try
		{
			using (var owner = LabHost.Start(new LabOptions(home, 0, null, null, true)))
			{
				owner.Log.Write("test", "owner-marker");

				var error = Assert.Throws<LabException>(() => LabHost.Start(new LabOptions(home, 0, null, null, true)));
				Assert.Equal("home-locked", error.Code);
			}

			Assert.Contains("owner-marker", File.ReadAllText(logPath));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task ShutdownCommandNotifiesSessionsAndTearsDown()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var port = host.BoundPort;
			using var requester = new System.Net.Sockets.TcpClient();
			await session.ConnectLabAsync(requester, port);
			using var observer = new System.Net.Sockets.TcpClient();
			await session.ConnectLabAsync(observer, port);
			using var reader = new StreamReader(requester.GetStream());
			using var writer = new StreamWriter(requester.GetStream()) { AutoFlush = true };
			using var observerReader = new StreamReader(observer.GetStream());
			Assert.StartsWith("* lab ready", await session.ReadLineAsync(reader));
			Assert.StartsWith("* lab ready", await session.ReadLineAsync(observerReader));

			async Task<string> Command(string line)
			{
				await session.WriteLineAsync(writer, line);
				return await NextLine(reader);
			}

			async Task<string> NextLine(StreamReader source)
			{
				while (true)
				{
					var next = await session.ReadLineAsync(source);

					if (next == null || (!next.Contains(" device-changed ") && !next.EndsWith(" lease=granted")))
						return next;
				}
			}

			Assert.StartsWith("OK", await Command("register name=vm kind=virtual-qemu platform=x86"));
			Assert.Equal("OK selected=vm", await Command("select vm"));
			Assert.StartsWith("ERR unsupported", await Command("shutdown device=vm"));
			Assert.StartsWith("ERR bad-command", await Command("shutdown unexpected"));
			Assert.False(host.Completion.IsCompleted);
			Assert.Equal("OK lab shutting-down", await Command("shutdown"));
			Assert.Equal("* lab shutting-down", await NextLine(observerReader));
			await session.RunAsync("lab shutdown", token => host.Completion.WaitAsync(token));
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
	public async Task QuitAndExitAreUnknownWireCommands(string command)
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			using var client = new System.Net.Sockets.TcpClient();
			await session.ConnectLabAsync(client, host.BoundPort);
			using var reader = new StreamReader(client.GetStream());
			using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			Assert.StartsWith("* lab ready", await session.ReadLineAsync(reader));
			await session.WriteLineAsync(writer, command);
			Assert.StartsWith("ERR unknown-command", await session.ReadLineAsync(reader));
			Assert.False(host.Completion.IsCompleted);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void NoAutorunSkipsHandedAndHomeStartupScripts()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(home);

		var handed = Path.Combine(home, "handed.script");
		File.WriteAllText(handed, "register name=handed-vm kind=virtual-qemu platform=x86\n");
		File.WriteAllText(Path.Combine(home, "lab.script"), "register name=home-vm kind=virtual-qemu platform=x86\n");

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, handed, true, NoAutorun: true));
			Assert.Empty(host.Devices.Devices);
			Assert.Null(host.ScriptExitCode);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void DisposalDoesNotClearReplacementInstanceRecord()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var replacement = new InstanceRecord
			{
				InstanceId = "ZZZ-999",
				Port = 12345,
				LabPid = 999999,
				LabStarted = DateTimeOffset.Now,
			};
			new LabHome(home).SaveInstanceRecord(replacement);

			host.Dispose();
			Assert.Equal("ZZZ-999", new LabHome(home).LoadInstanceRecord()?.InstanceId);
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
			File.WriteAllText(script, "register name=vm kind=virtual-qemu platform=x86\n");
			var called = false;

			using var host = LabHost.Start(new LabOptions(home, 0, null, script, true), listening =>
			{
				using var client = new System.Net.Sockets.TcpClient();
				session.ConnectLabAsync(client, listening.BoundPort).GetAwaiter().GetResult();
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
