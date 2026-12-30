// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Lab;

// The minimal protocol client a script runs on (spec 17.3: a
// script is a non-interactive client). It speaks the same wire
// protocol as any other client - greeting, one final response
// per command, counted data blocks - over a loopback connection
// to the lab it scripts.
internal sealed class ScriptClient : IDisposable
{
	private readonly Stream stream;
	private readonly List<byte> buffer = new List<byte>();
	private readonly List<string> pendingRunResults = new List<string>();

	public ScriptClient(Stream stream)
	{
		this.stream = stream;

		// The greeting is the first line on the connection.
		ReadLine();
	}

	// Sends one command and reads until its final response,
	// returning every line consumed along the way (feedback and
	// reply data included); the last entry is the final response.
	public List<string> Transact(string command, bool preserveRunResults = false)
	{
		var bytes = Encoding.UTF8.GetBytes(command + "\n");
		stream.Write(bytes, 0, bytes.Length);

		var lines = new List<string>();

		while (true)
		{
			var line = ReadLine();

			if (preserveRunResults && IsRunResult(line))
			{
				pendingRunResults.Add(line);
				continue;
			}

			lines.Add(line);

			if (line.StartsWith("OK") || line.StartsWith("ERR"))
				return lines;
		}
	}

	// Reads until a line matches (used to await run verdicts,
	// which arrive after the run command's own response).
	public string WaitForLine(Func<string, bool> matches, TimeSpan timeout)
	{
		var index = pendingRunResults.FindIndex(line => matches(line));

		if (index >= 0)
		{
			var pending = pendingRunResults[index];
			pendingRunResults.RemoveAt(index);
			return pending;
		}

		var deadline = DateTimeOffset.Now + timeout;

		while (DateTimeOffset.Now < deadline)
		{
			var line = ReadLine();

			if (matches(line))
				return line;

			if (IsRunResult(line))
				pendingRunResults.Add(line);
		}

		return null;
	}

	private static bool IsRunResult(string line)
		=> (line.StartsWith("OK ") || line.StartsWith("ERR ")) && line.Contains(" run=") && line.Contains(" result=");

	private string ReadLine()
	{
		while (true)
		{
			var newline = buffer.IndexOf((byte)'\n');

			if (newline >= 0)
			{
				var line = Encoding.UTF8.GetString(buffer.Take(newline).ToArray()).TrimEnd('\r');
				buffer.RemoveRange(0, newline + 1);

				if (line.StartsWith("--- data"))
				{
					ConsumeBlock(line);
					continue;
				}

				return line;
			}

			var chunk = new byte[8192];
			var read = stream.Read(chunk, 0, chunk.Length);

			if (read == 0)
				throw new IOException("The lab closed the connection.");

			buffer.AddRange(chunk.AsSpan(0, read).ToArray());
		}
	}

	private void ConsumeBlock(string header)
	{
		var bytes = 0;

		foreach (var part in header.Split(' '))
		{
			if (part.StartsWith("bytes="))
				bytes = int.Parse(part[6..]);
		}

		// Payload plus its trailing newline, then the end line.
		ReadExact(bytes + 1);
		ReadLine();
	}

	private void ReadExact(int count)
	{
		while (buffer.Count < count)
		{
			var chunk = new byte[8192];
			var read = stream.Read(chunk, 0, chunk.Length);

			if (read == 0)
				throw new IOException("The lab closed the connection mid-block.");

			buffer.AddRange(chunk.AsSpan(0, read).ToArray());
		}

		buffer.RemoveRange(0, count);
	}

	public void Dispose() => stream?.Dispose();
}
