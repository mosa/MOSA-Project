// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal static class Program
{
	private static int Main(string[] args)
	{
		if (args.Length > 0 && args[0] == "connect")
			return ConnectClient.Run(args[1..]);

		var mode = "console";
		var modeSpecified = false;
		var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "MosaLab");
		var host = "localhost";
		var port = 4100;
		string bind = null;
		string script = null;
		var noAutorun = false;
		var noTemplateLibrary = false;
		var noPowerRegistry = false;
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

				case "--home" when i + 1 < args.Length:
					home = args[++i];
					homeSpecified = true;
					break;

				case "--host" when i + 1 < args.Length:
					host = args[++i];
					hostSpecified = true;
					break;

				case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var parsed) && parsed is > 0 and <= 65535:
					port = parsed;
					i++;
					break;

				case "--bind" when i + 1 < args.Length:
					bind = args[++i];
					break;

				case "--script" when i + 1 < args.Length:
					script = args[++i];
					break;

				case "--no-autorun":
					noAutorun = true;
					break;

				case "--no-template-library":
					noTemplateLibrary = true;
					break;

				case "--no-power-registry":
					noPowerRegistry = true;
					break;

				case "--exit-on-disconnect":
					exitOnDisconnect = true;
					break;

				case "--set" when i + 1 < args.Length:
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
			|| (mode != "service" && (homeSpecified || bind != null || noAutorun || noTemplateLibrary || noPowerRegistry))
			|| (mode == "shutdown" && (script != null || exitOnDisconnect)))
			return Usage();

		if (mode == "service")
			return RunService(new LabOptions(home, port, bind, null, false, NoTemplateLibrary: noTemplateLibrary, NoAutorun: noAutorun, NoPowerRegistry: noPowerRegistry));

		if (mode == "shutdown")
			return ShutdownAsync(host, port).GetAwaiter().GetResult();

		if (script != null)
			return RunScriptAsync(host, port, script, variables).GetAwaiter().GetResult();

		var connectArgs = new List<string> { "--host", host, "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture) };

		if (exitOnDisconnect)
			connectArgs.Add("--exit-on-disconnect");

		return ConnectClient.Run(connectArgs.ToArray());
	}

	private static int Usage()
	{
		Console.Error.WriteLine("Usage: Mosa.Tool.Lab -service [--home folder] [--port n] [--no-autorun] [--no-power-registry] | [-console] [--host host] [--port n] [--script file] [--set name=value] [--exit-on-disconnect] | -shutdown [--host host] [--port n]");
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

			using var lab = LabHost.Start(options);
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

	private static async Task<int> ShutdownAsync(string host, int port)
	{
		try
		{
			using var client = new TcpClient();
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
			await client.ConnectAsync(host, port, timeout.Token);
			using var reader = new StreamReader(client.GetStream());
			using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
			await writer.WriteLineAsync("shutdown");

			while (await reader.ReadLineAsync(timeout.Token) is { } line)
			{
				if (line.StartsWith("OK") || line.StartsWith("ERR"))
					break;
			}
		}
		catch (Exception exception) when (exception is SocketException or IOException or OperationCanceledException)
		{
			// Stopping an absent service is a no-op.
		}

		return 0;
	}

	private static async Task<int> RunScriptAsync(string host, int port, string script, IReadOnlyDictionary<string, string> variables)
	{
		var elapsed = System.Diagnostics.Stopwatch.StartNew();

		while (true)
		{
			using var client = new TcpClient();

			try
			{
				using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
				await client.ConnectAsync(host, port, timeout.Token);
				var stream = client.GetStream();
				var greeting = await ScriptRunner.ReadConsoleGreetingAsync(stream, timeout.Token, Console.WriteLine);
				return ScriptRunner.RunConsole(stream, script, variables, Console.Out, greeting);
			}
			catch (Exception exception) when (exception is SocketException or OperationCanceledException or IOException or LabException)
			{
				if (elapsed.Elapsed >= TimeSpan.FromSeconds(5))
				{
					Console.Error.WriteLine($"ERR connection timed out: {exception.Message}");
					return 2;
				}
			}

			await Task.Delay(200);
		}
	}
}
