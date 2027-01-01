// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;
using System.Text;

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
	public static int Run(LabHost host, string path, IReadOnlyDictionary<string, string> passedIn = null)
		=> Run(host, path, passedIn, duration => Thread.Sleep(duration));

	internal static int Run(LabHost host, string path, IReadOnlyDictionary<string, string> passedIn, Action<TimeSpan> sleep)
	{
		var stream = host.CreateLocalSession(out var session);
		using var sessionScope = session;
		using var client = new ScriptClient(stream);

		return RunCore(client, path, sleep, message => host.Log.Write("script", message),
			() => new ScriptVariables(host, path, passedIn), false);
	}

	/// <summary>Reads and validates the greeting without consuming later protocol bytes.</summary>
	/// <remarks>Set a read timeout or close the stream to interrupt a blocked read. Reconnect after a failure.</remarks>
	public static string ReadConsoleGreeting(Stream stream) => ReadConsoleGreeting(stream, null);

	/// <summary>Reads the greeting and reports preceding feedback lines.</summary>
	public static string ReadConsoleGreeting(Stream stream, Action<string> feedback)
	{
		var bytes = new List<byte>();

		while (true)
		{
			var value = stream.ReadByte();
			var greeting = AcceptGreetingByte(value, bytes, feedback);

			if (greeting != null)
				return greeting;
		}
	}

	/// <summary>Reads the greeting asynchronously, reporting preceding feedback and honoring a whole-handshake cancellation deadline.</summary>
	/// <remarks>Use a cancellation token with a timeout and reconnect after cancellation or failure. The stream must support cancellable asynchronous reads.</remarks>
	public static async Task<string> ReadConsoleGreetingAsync(Stream stream, CancellationToken cancellationToken, Action<string> feedback = null)
	{
		var bytes = new List<byte>();
		var one = new byte[1];

		while (true)
		{
			var read = await stream.ReadAsync(one.AsMemory(), cancellationToken).ConfigureAwait(false);
			var greeting = AcceptGreetingByte(read == 0 ? -1 : one[0], bytes, feedback);

			if (greeting != null)
				return greeting;
		}
	}

	private static string AcceptGreetingByte(int value, List<byte> bytes, Action<string> feedback)
	{
		if (value < 0)
			throw new IOException("The lab closed the connection before its greeting.");

		if (value != '\n')
		{
			if (bytes.Count == 8192)
				throw new IOException("The lab greeting exceeds the protocol line limit.");

			bytes.Add((byte)value);
			return null;
		}

		var line = Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\r');
		bytes.Clear();

		if (line.StartsWith("* lab ready", StringComparison.Ordinal))
		{
			GreetingFields(line);
			return line;
		}

		if (!line.StartsWith("* ", StringComparison.Ordinal))
			throw new LabException("bad-greeting", "Expected lab greeting or feedback.");

		feedback?.Invoke(line);
		return null;
	}

	/// <summary>Runs a console script on a connected stream. The stream is closed on return.</summary>
	/// <returns>0 for success, 1 for a failed run, or 2 for a script or connection error.</returns>
	public static int RunConsole(Stream stream, string path, IReadOnlyDictionary<string, string> passedIn, TextWriter output)
		=> RunConsole(stream, path, passedIn, output, null);

	/// <summary>Runs a console script after the greeting was consumed by <see cref="ReadConsoleGreeting"/>. The stream is closed on return.</summary>
	public static int RunConsole(Stream stream, string path, IReadOnlyDictionary<string, string> passedIn, TextWriter output, string greeting)
	{
		var writer = TextWriter.Synchronized(output);
		using var streamScope = stream;

		try
		{
			void Display(string line) { writer.WriteLine(line); writer.Flush(); }
			greeting ??= ReadConsoleGreeting(stream, Display);
			using var client = new ScriptClient(stream, Display, text => { writer.Write(text); writer.Flush(); }, greeting);
			var pairs = GreetingFields(client.Greeting);
			var home = pairs["home"];
			var instance = pairs["instance"];
			var port = pairs["port"];

			bool MacRegistered(string mac)
			{
				var reply = client.Transact("list devices");

				if (!reply[^1].StartsWith("OK", StringComparison.Ordinal))
					throw new LabException("list-failed", reply[^1]);

				foreach (var line in reply)
				{
					if (!line.StartsWith("# ", StringComparison.Ordinal))
						continue;

					var fields = new Dictionary<string, string>(StringComparer.Ordinal);
					Channel.ParsePairs(Channel.Split(line), 1, fields, new List<string>());

					if (fields.TryGetValue("mac", out var registered) && string.Equals(mac, registered, StringComparison.OrdinalIgnoreCase))
						return true;
				}

				return false;
			}

			DateTimeOffset LocalClock()
			{
				var reply = client.Transact("clock");
				var fields = new Dictionary<string, string>(StringComparer.Ordinal);
				Channel.ParsePairs(Channel.Split(reply[^1]), 1, fields, new List<string>());

				if (!reply[^1].StartsWith("OK ", StringComparison.Ordinal) ||
					!fields.TryGetValue("local-time", out var value) ||
					!DateTimeOffset.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
					throw new LabException("clock-unavailable", "The lab did not provide a valid local clock.");

				return time;
			}

			return RunCore(client, path, duration => Thread.Sleep(duration),
				message => { writer.WriteLine(message); writer.Flush(); },
				() => new ScriptVariables(home, instance, port, path, passedIn, MacRegistered, localClock: LocalClock), true);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException or LabException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
		{
			writer.WriteLine($"script: {exception.Message}");
			writer.Flush();
			return 2;
		}
	}

	private static Dictionary<string, string> GreetingFields(string greeting)
	{
		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
		Channel.ParsePairs(Channel.Split(greeting), 3, pairs, new List<string>());

		if (!greeting.StartsWith("* lab ready ", StringComparison.Ordinal) ||
			!pairs.ContainsKey("home") || !pairs.ContainsKey("instance") || !pairs.ContainsKey("port"))
			throw new LabException("bad-greeting", "The lab greeting is missing its identity.");

		return pairs;
	}

	private static int RunCore(ScriptClient client, string path, Action<TimeSpan> sleep, Action<string> log, Func<ScriptVariables> createVariables, bool console)
	{
		string[] lines;

		try
		{
			lines = File.ReadAllLines(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			log($"could not read {path}: {exception.Message}");
			return 2;
		}

		var outstanding = new List<string>();
		var name = Path.GetFileName(path);
		ScriptVariables variables;

		try
		{
			variables = createVariables();
		}
		catch (Exception exception) when (exception is LabException or ArgumentException or NotSupportedException)
		{
			log($"{name}: {exception.Message}");
			return 2;
		}

		for (var i = 0; i < lines.Length; i++)
		{
			var command = lines[i].Trim();

			if (command.Length == 0 || command.StartsWith("#"))
				continue;

			try
			{
				if (variables.TryAssignment(command))
					continue;

				command = variables.Expand(command);
			}
			catch (Exception exception) when (exception is LabException or IOException or ObjectDisposedException)
			{
				log($"{name}:{i + 1}: {exception.Message}");
				return 2;
			}

			var bestEffort = command.StartsWith('?');

			if (bestEffort)
				command = command[1..].TrimStart();

			if (command.Length == 0)
			{
				log($"{name}:{i + 1}: empty command after substitution.");
				return 2;
			}

			if (console && (command == "quit" || command == "exit"))
			{
				var failed = false;

				foreach (var runId in outstanding)
				{
					var verdict = client.TakeRunResult(runId);

					if (verdict != null && !Passed(verdict))
						failed = true;
				}

				return failed ? 1 : 0;
			}

			if (command == "delay" || command.StartsWith("delay ") || command.StartsWith("delay\t"))
			{
				var value = command[5..].Trim();

				if (!ScriptDelay.TryParse(value, out var duration))
				{
					log($"{name}:{i + 1}: invalid delay \"{value}\".");
					return 2;
				}

				try
				{
					ScriptDelay.Wait(duration, sleep, () =>
					{
						var reply = client.Transact("show lab", preserveRunResults: true)[^1];

						if (!reply.StartsWith("OK"))
							throw new LabException("keepalive-failed", reply);
					});
				}
				catch (Exception exception) when (exception is IOException or ObjectDisposedException or LabException)
				{
					log($"{name}:{i + 1}: delay keepalive failed: {exception.Message}");
					return 2;
				}

				continue;
			}

			List<string> consumed;

			try
			{
				consumed = client.Transact(command, stopOnError: !bestEffort);
			}
			catch (Exception exception) when (exception is IOException or ObjectDisposedException or LabException or ArgumentException)
			{
				log($"{name}:{i + 1}: {command} -> connection lost: {exception.Message}");
				return 2;
			}

			var final = consumed[^1];
			log($"{name}:{i + 1}: {command} -> {final}");

			foreach (var line in consumed)
			{
				var started = IndexOfRun(line, " started");

				if (started != null)
					outstanding.Add(started);
			}

			if (command == "shutdown")
				break;

			if (consumed.Any(line => line.StartsWith("ERR", StringComparison.Ordinal)) && !bestEffort)
			{
				// A run whose start failed reports here too; a
				// started run's verdict arrives later and is a
				// result (1), never a script error (2).
				log($"{name}:{i + 1}: command failed; script stops.");
				return 2;
			}
		}

		var runFailed = false;

		foreach (var runId in outstanding)
		{
			string terminal;

			try
			{
				terminal = client.WaitForLine(line => line.Contains($" run={runId} "), TimeSpan.FromMinutes(20));
			}
			catch (Exception exception) when (exception is IOException or ObjectDisposedException or LabException)
			{
				log($"run {runId}: connection lost: {exception.Message}");
				return 2;
			}

			if (terminal == null)
			{
				log($"run {runId}: no verdict arrived; script fails.");
				return 2;
			}

			log($"run {runId}: {terminal}");

			if (!Passed(terminal))
				runFailed = true;
		}

		return runFailed ? 1 : 0;
	}

	private static bool Passed(string line)
	{
		var fields = new Dictionary<string, string>(StringComparer.Ordinal);
		Channel.ParsePairs(Channel.Split(line), 1, fields, new List<string>());
		return fields.TryGetValue("result", out var result) && result == "PASS";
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
