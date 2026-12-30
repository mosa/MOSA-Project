// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// Executes a lab script (spec 17.3): one protocol command per
// line, '#' comments, through a real client connection, so a
// script exercises exactly what any client would. Run commands
// are waited out - the script does not finish while runs it
// started are still going - and their verdicts set the result:
//
//   0  every command succeeded and every run passed
//   1  at least one run finished with a non-PASS verdict
//   2  a command failed, or the script could not be read/run
//
// The 0/1/2 split is the CI contract the v1.5 drivers rely on.
public static class ScriptRunner
{
	public static int Run(LabHost host, string path)
	{
		string[] lines;

		try
		{
			lines = File.ReadAllLines(path);
		}
		catch (Exception exception)
		{
			host.Log.Write("script", $"could not read {path}: {exception.Message}");
			return 2;
		}

		var stream = host.CreateLocalSession(out var session);
		using var client = new ScriptClient(stream);
		using var sessionScope = session;
		var outstanding = new List<string>();
		var name = Path.GetFileName(path);

		for (var i = 0; i < lines.Length; i++)
		{
			var command = lines[i].Trim();

			if (command.Length == 0 || command.StartsWith("#"))
				continue;

			List<string> consumed;

			try
			{
				consumed = client.Transact(command);
			}
			catch (Exception exception)
			{
				host.Log.Write("script", $"{name}:{i + 1}: {command} -> connection lost: {exception.Message}");
				return 2;
			}

			var final = consumed[^1];
			host.Log.Write("script", $"{name}:{i + 1}: {command} -> {final}");

			foreach (var line in consumed)
			{
				var started = IndexOfRun(line, " started");

				if (started != null)
					outstanding.Add(started);
			}

			if (command == "shutdown")
				break;

			if (final.StartsWith("ERR"))
			{
				// A run whose start failed reports here too; a
				// started run's verdict arrives later and is a
				// result (1), never a script error (2).
				host.Log.Write("script", $"{name}:{i + 1}: command failed; script stops.");
				return 2;
			}
		}

		var runFailed = false;

		foreach (var runId in outstanding)
		{
			var terminal = client.WaitForLine(line => line.Contains($"run={runId} result="), TimeSpan.FromMinutes(20));

			if (terminal == null)
			{
				host.Log.Write("script", $"run {runId}: no verdict arrived; script fails.");
				return 2;
			}

			host.Log.Write("script", $"run {runId}: {terminal}");

			if (!terminal.Contains("result=PASS"))
				runFailed = true;
		}

		return runFailed ? 1 : 0;
	}

	private static string IndexOfRun(string line, string suffix)
	{
		var marker = line.IndexOf(" run=", StringComparison.Ordinal);

		if (marker < 0 || !line.EndsWith(suffix, StringComparison.Ordinal))
			return null;

		var start = marker + 5;
		var end = line.IndexOf(' ', start);
		return end < 0 ? line[start..^suffix.Length] : line[start..end];
	}
}
