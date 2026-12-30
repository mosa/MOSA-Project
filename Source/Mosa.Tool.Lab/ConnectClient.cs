// Copyright (c) MOSA Project. Licensed under the New BSD License.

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
		var exitOnDisconnect = false;

		for (var i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--host" when i + 1 < args.Length:
					host = args[++i];
					break;

				case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out var parsed) && parsed is > 0 and <= 65535:
					port = parsed;
					i++;
					break;

				case "--exit-on-disconnect":
					exitOnDisconnect = true;
					break;

				default:
					Console.WriteLine("Usage: Mosa.Tool.Lab connect [--host <host>] [--port <n>] [--exit-on-disconnect]");
					return 2;
			}
		}

		var state = new State();
		using var connection = new InteractiveConnection(host, port, exitOnDisconnect, Console.In, Console.Out,
			input => { lock (state) return Translate(input, state); },
			line => { lock (state) return ProcessLine(line, state); },
			() => { lock (state) return state.Target; });
		return connection.RunAsync().GetAwaiter().GetResult();
	}

	private static bool ProcessLine(string line, State state)
	{
		if (line.StartsWith("OK selected="))
			state.Target = line["OK selected=".Length..] is var selected && selected != "none" ? selected : null;

		if (!state.FilterStatus)
			return true;

		var final = line.StartsWith("OK") || line.StartsWith("ERR");
		var visible = final || (state.Target != null && line.Contains(state.Target));

		if (final)
			state.FilterStatus = false;

		return visible;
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
