// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal static class Program
{
	internal const string DefaultHost = "127.0.0.1";

	internal static int Main(string[] args)
	{
		if (args.Length > 0 && args[0] == "connect")
			return ConnectClient.Run(args[1..]);

		if (args.Length > 0 && args[0] == "-interactive")
			return InteractiveConsole.Run(args[1..]);

		var mode = "console";
		var modeSpecified = false;
		var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "MosaLab");
		var host = DefaultHost;
		var port = 4100;
		string bind = null;
		string script = null;
		var noAutorun = false;
		var noTemplateLibrary = false;
		var powerRegistry = false;
		var exitOnDisconnect = false;
		var homeSpecified = false;
		var hostSpecified = false;
		var variables = new Dictionary<string, string>(StringComparer.Ordinal);

		for (var i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "-service" or "-console" or "-shutdown":
					if (modeSpecified)
						return Usage();

					mode = args[i][1..];
					modeSpecified = true;
					break;

				case "-home" when i + 1 < args.Length:
					home = args[++i];
					homeSpecified = true;
					break;

				case "-host" when i + 1 < args.Length:
					host = args[++i];
					hostSpecified = true;
					break;

				case "-port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var parsed) && parsed is > 0 and <= 65535:
					port = parsed;
					i++;
					break;

				case "-bind" when i + 1 < args.Length:
					bind = args[++i];
					break;

				case "-script" when i + 1 < args.Length:
					script = args[++i];
					break;

				case "-no-autorun":
					noAutorun = true;
					break;

				case "-no-template-library":
					noTemplateLibrary = true;
					break;

				case "--power-registry":
					powerRegistry = true;
					break;

				case "-exit-on-disconnect":
					exitOnDisconnect = true;
					break;

				case "-set" when i + 1 < args.Length:
					var assignment = args[++i];
					var split = assignment.IndexOf('=');

					if (split <= 0 || !ScriptVariables.IsUserName(assignment[..split]))
						return Usage();

					variables[assignment[..split]] = assignment[(split + 1)..];
					break;

				default:
					return Usage();
			}
		}

		if ((variables.Count > 0 && script == null)
			|| (mode == "service" && (hostSpecified || script != null || exitOnDisconnect))
			|| (mode != "service" && (homeSpecified || bind != null || noAutorun || noTemplateLibrary || powerRegistry))
			|| (mode == "shutdown" && (script != null || exitOnDisconnect)))
			return Usage();

		if (mode == "service")
			return RunService(new LabOptions(home, port, bind, null, false, NoTemplateLibrary: noTemplateLibrary, NoAutorun: noAutorun, PowerRegistry: powerRegistry));

		if (mode == "shutdown")
			return ShutdownAsync(host, port).GetAwaiter().GetResult();

		if (script != null)
			return RunScriptAsync(host, port, script, variables).GetAwaiter().GetResult();

		var connectArgs = new List<string> { "-host", host, "-port", port.ToString(System.Globalization.CultureInfo.InvariantCulture) };

		if (exitOnDisconnect)
			connectArgs.Add("-exit-on-disconnect");

		return ConnectClient.Run(connectArgs.ToArray());
	}

	private static int Usage()
	{
		Console.Error.WriteLine("Usage: Mosa.Tool.Lab -service [-home folder] [-port n] [-bind address] [-no-autorun] [-no-template-library] [--power-registry] | [-console] [-host host] [-port n] [-script file] [-set name=value] [-exit-on-disconnect] | -interactive [-host host] [-port n] | -shutdown [-host host] [-port n]");
		return 2;
	}

	private static bool AlreadyRunning(LabOptions options)
	{
		var record = new LabHome(options.Home).LoadInstanceRecord();
		return record != null && record.Port == options.Port && record.IsLive();
	}

	private static int RunService(LabOptions options)
	{
		try
		{
			if (AlreadyRunning(options))
				return 0;

			using var lab = LabHost.Start(options, host => host.ConnectionAccepted += (session, endpoint) =>
				Console.WriteLine($"Connection accepted: session={session} from={endpoint}"));
			ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; lab.RequestShutdown("signal"); };
			Console.CancelKeyPress += cancel;

			try
			{
				Console.WriteLine($"Mosa.Tool.Lab home={options.Home} port={lab.BoundPort} instance={lab.InstanceId}");
				lab.Completion.GetAwaiter().GetResult();
			}
			finally
			{
				Console.CancelKeyPress -= cancel;
			}

			return 0;
		}
		catch (LabException exception) when (exception.Code == "home-locked" && AlreadyRunning(options))
		{
			return 0;
		}
		catch (Exception exception) when (exception is LabException or IOException or SocketException or UnauthorizedAccessException or FormatException or ArgumentException)
		{
			Console.Error.WriteLine($"ERR service {exception.Message}");
			return 2;
		}
	}

	internal static async Task<TcpClient> ConnectAsync(string host, int port, CancellationToken cancellation)
	{
		if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
		{
			using var ipv4Timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
			ipv4Timeout.CancelAfter(TimeSpan.FromMilliseconds(500));

			try
			{
				return await ConnectAddressAsync(System.Net.IPAddress.Loopback, port, ipv4Timeout.Token);
			}
			catch (Exception exception) when (Socket.OSSupportsIPv6 && !cancellation.IsCancellationRequested
				&& exception is SocketException or OperationCanceledException)
			{
				return await ConnectAddressAsync(System.Net.IPAddress.IPv6Loopback, port, cancellation);
			}
		}

		var client = new TcpClient();

		try
		{
			await client.ConnectAsync(host, port, cancellation);
			return client;
		}
		catch
		{
			client.Dispose();
			throw;
		}
	}

	private static async Task<TcpClient> ConnectAddressAsync(System.Net.IPAddress address, int port, CancellationToken cancellation)
	{
		var client = new TcpClient(address.AddressFamily);

		try
		{
			await client.ConnectAsync(address, port, cancellation);
			return client;
		}
		catch
		{
			client.Dispose();
			throw;
		}
	}

	internal static async Task<int> ShutdownAsync(string host, int port)
	{
		TcpClient client;
		try
		{
			using var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
			client = await ConnectAsync(host, port, connectTimeout.Token);
		}
		catch (SocketException exception) when (exception.SocketErrorCode == SocketError.ConnectionRefused)
		{
			// Stopping an absent service is a no-op.
			return 0;
		}
		catch (OperationCanceledException)
		{
			// No connection was established, so there is no service to acknowledge.
			return 0;
		}
		catch (SocketException exception)
		{
			Console.Error.WriteLine($"ERR shutdown connection failed: {exception.Message}");
			return 2;
		}

		using (client)
		try
		{
			using var acknowledgementTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
			var stream = client.GetStream();
			await ScriptRunner.ReadConsoleGreetingAsync(stream, acknowledgementTimeout.Token);
			await stream.WriteAsync("shutdown\n"u8.ToArray(), acknowledgementTimeout.Token);
			using var reader = new StreamReader(stream);

			while (await reader.ReadLineAsync(acknowledgementTimeout.Token) is { } line)
			{
				if (line == "OK lab shutting-down")
					return 0;
				if (line.StartsWith("ERR", StringComparison.Ordinal))
				{
					Console.Error.WriteLine($"ERR shutdown failed: {line}");
					return 2;
				}
			}

			Console.Error.WriteLine("ERR shutdown failed: service closed the connection without acknowledgement");
			return 2;
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException or SocketException or LabException)
		{
			Console.Error.WriteLine($"ERR shutdown acknowledgement failed: {exception.Message}");
			return 2;
		}
	}

	internal static async Task<int> RunScriptAsync(string host, int port, string script, IReadOnlyDictionary<string, string> variables,
		TimeSpan? startupWait = null, TimeSpan? connectionTimeout = null, TextWriter error = null)
	{
		var elapsed = System.Diagnostics.Stopwatch.StartNew();
		var wait = startupWait ?? TimeSpan.FromSeconds(5);
		var attemptTimeout = connectionTimeout ?? TimeSpan.FromSeconds(2);
		error ??= Console.Error;

		while (true)
		{
			try
			{
				using var timeout = new CancellationTokenSource(attemptTimeout);
				using var client = await ConnectAsync(host, port, timeout.Token);
				var stream = client.GetStream();
				var greeting = await ScriptRunner.ReadConsoleGreetingAsync(stream, timeout.Token, Console.WriteLine);
				return ScriptRunner.RunConsole(stream, script, variables, Console.Out, greeting);
			}
			catch (Exception exception) when (exception is SocketException or OperationCanceledException or IOException or LabException)
			{
				if (elapsed.Elapsed >= wait)
				{
					error.WriteLine($"ERR connection timed out: {exception.Message}");
					return 2;
				}
			}

			await Task.Delay(200);
		}
	}
}
