// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal static class Program
{
	private static int Main(string[] args)
	{
		if (args.Length > 0 && args[0] == "connect")
			return ConnectClient.Run(args[1..]);

		var options = ParseOptions(args);

		if (options == null)
		{
			Console.WriteLine("Usage: Mosa.Tool.Lab --home <folder> --port <tcp-port> [--bind <address>] [--script <path>] [--automated]");
			Console.WriteLine("       Mosa.Tool.Lab connect [--host <host>] [--port <n>]");
			return 2;
		}

		LabHost host;

		try
		{
			host = LabHost.Start(options);
		}
		catch (LabException exception)
		{
			Console.WriteLine($"ERR {exception.Code} {exception.Message}");
			return 1;
		}

		using var _ = host;

		Console.WriteLine($"Mosa.Tool.Lab home={options.Home} port={options.Port} instance={host.InstanceId}");

		if (!options.Automated)
		{
			Console.WriteLine("Press Enter to shut down.");
			Console.ReadLine();
			host.RequestShutdown("console");
		}

		host.Completion.Wait();
		return host.ScriptExitCode ?? 0;
	}

	private static LabOptions ParseOptions(string[] args)
	{
		string home = null;
		var port = 4100;
		string bind = null;
		string script = null;
		var automated = false;

		for (var i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--home" when i + 1 < args.Length:
					home = args[++i];
					break;

				case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var parsed):
					port = parsed;
					i++;
					break;

				case "--bind" when i + 1 < args.Length:
					bind = args[++i];
					break;

				case "--script" when i + 1 < args.Length:
					script = args[++i];
					break;

				case "--automated":
					automated = true;
					break;

				default:
					return null;
			}
		}

		if (home == null)
			return null;

		return new LabOptions(home, port, bind, script, automated);
	}
}
