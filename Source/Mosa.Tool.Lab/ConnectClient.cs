// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;

namespace Mosa.Tool.Lab;

// The trivial interactive client (spec 17): a pipe between the
// console and a running lab, plus the client-side shorthand the
// design allows it - the aliases live here and only here; the
// wire always carries full protocol commands. The prompt shows
// the selected target; "q" quits the client only, never the lab.
internal static class ConnectClient
{
	// What the client remembers: the selected target (learned
	// from the lab's own responses), the last run command (for
	// "r"), and a one-shot status filter (for "st").
	private sealed class State
	{
		public string Target;
		public string LastRun;
		public bool FilterStatus;
	}

	public static int Run(string[] args)
	{
		var host = "localhost";
		var port = 4100;

		for (var i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--host" when i + 1 < args.Length:
					host = args[++i];
					break;

				case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var parsed):
					port = parsed;
					i++;
					break;

				default:
					Console.WriteLine("Usage: Mosa.Tool.Lab connect [--host <host>] [--port <n>]");
					return 2;
			}
		}

		using var client = new TcpClient();

		try
		{
			client.Connect(host, port);
		}
		catch (SocketException exception)
		{
			Console.WriteLine($"Cannot connect to {host}:{port}: {exception.Message}");
			return 1;
		}

		var stream = client.GetStream();
		var reader = new StreamReader(stream);
		var writer = new StreamWriter(stream) { AutoFlush = true };
		var state = new State();

		var pump = new Thread(() => Pump(reader, state)) { IsBackground = true };
		pump.Start();

		while (true)
		{
			Console.Write(state.Target == null ? "lab> " : $"lab[{state.Target}]> ");
			var input = Console.ReadLine();

			if (input == null || input == "q")
				break;

			var send = Translate(input.Trim(), state);

			if (send == null)
				continue;

			try
			{
				writer.WriteLine(send);
			}
			catch (IOException)
			{
				Console.WriteLine("(the lab closed the connection)");
				return 1;
			}
		}

		return 0;
	}

	private static void Pump(StreamReader reader, State state)
	{
		while (reader.ReadLine() is { } line)
		{
			if (line.StartsWith("OK selected="))
				state.Target = line["OK selected=".Length..] is var selected && selected != "none" ? selected : null;

			if (state.FilterStatus)
			{
				var final = line.StartsWith("OK") || line.StartsWith("ERR");

				if (final || (state.Target != null && line.Contains(state.Target)))
					Console.WriteLine(line);

				if (final)
					state.FilterStatus = false;

				continue;
			}

			Console.WriteLine(line);
		}
	}

	// The alias table (client-side only, spec 17.2). Returns the
	// protocol line to send, or null when the input was handled
	// locally (or deliberately not sent).
	private static string Translate(string input, State state)
	{
		if (input.Length == 0)
			return null;

		var word = input.Split(' ')[0];

		switch (word)
		{
			case "t":
				return input.Length == 1 ? "select none" : "select " + input[2..];

			case "on" or "o" when input == word:
				return "power on";

			case "off" or "f" when input == word:
				return "power off";

			case "cycle" or "c" when input == word:
				return "power cycle";

			case "wake" or "w" when input == word:
				return "wake";

			case "reboot" or "b" when input == word:
				return "reboot";

			case "shutdown" or "d" when input == word:
				// Bare protocol shutdown stops the LAB, not the
				// guest - the alias means the guest, so it needs
				// a target and names it explicitly.
				if (state.Target == null)
				{
					Console.WriteLine("(no target selected: bare shutdown would stop the lab, so nothing was sent - select a target first)");
					return null;
				}

				return $"shutdown device={state.Target}";

			case "r" when input == word:
				if (state.LastRun == null)
				{
					Console.WriteLine("(no run to repeat yet)");
					return null;
				}

				return state.LastRun;

			case "st" when input == word:
				state.FilterStatus = state.Target != null;
				return "status";

			default:
				if (word == "run")
					state.LastRun = input;

				return input;
		}
	}
}
