// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;

namespace Mosa.Utility.Lab;

internal sealed class ScriptClient : IDisposable
{
	private readonly Stream stream;
	private readonly Action<string> display;
	private readonly Action<string> displayPayload;
	private readonly List<byte> buffer = new List<byte>();
	private readonly List<string> pendingRunResults = new List<string>();
	private readonly object gate = new object();
	private readonly TimeSpan partialFailureTimeout;
	private List<string> response;
	private int remaining;
	private ExceptionDispatchInfo failure;
	private bool stopOnError;
	private bool disposed;

	public ScriptClient(Stream stream, Action<string> display = null, Action<string> displayPayload = null, string greeting = null, TimeSpan? partialFailureTimeout = null)
	{
		this.stream = stream;
		this.display = display;
		this.displayPayload = displayPayload;
		this.partialFailureTimeout = partialFailureTimeout ?? TimeSpan.FromSeconds(30);
		Greeting = greeting ?? ReadLine();
		display?.Invoke(Greeting);
		var pump = Task.Factory.StartNew(Pump, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		_ = pump.ContinueWith(task =>
		{
			lock (gate)
			{
				failure = ExceptionDispatchInfo.Capture(task.Exception.InnerException);
				Monitor.PulseAll(gate);
			}
		}, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
	}

	public string Greeting { get; }

	public List<string> Transact(string command, bool preserveRunResults = false, bool stopOnError = false)
	{
		lock (gate)
		{
			ThrowIfFailed();
			response = new List<string>();
			remaining = ExpectedReplies(command);
			this.stopOnError = stopOnError;
			var bytes = Encoding.UTF8.GetBytes(command + "\n");
			stream.Write(bytes, 0, bytes.Length);

			Stopwatch elapsed = null;

			while (remaining > 0 && failure == null)
			{
				if (elapsed == null && response.Any(line => line.StartsWith("ERR ", StringComparison.Ordinal)))
					elapsed = Stopwatch.StartNew();

				if (elapsed == null)
					Monitor.Wait(gate);
				else
				{
					var left = partialFailureTimeout - elapsed.Elapsed;

					if (left <= TimeSpan.Zero)
						throw new IOException("The lab did not finish its multi-device response after an error.");

					Monitor.Wait(gate, left);
				}
			}

			if (remaining > 0 || (failure != null && failure.SourceException is not IOException and not ObjectDisposedException))
				ThrowIfFailed();

			var result = response;
			response = null;
			return result;
		}
	}

	public string WaitForLine(Func<string, bool> matches, TimeSpan timeout)
	{
		var deadline = DateTime.UtcNow + timeout;

		lock (gate)
		{
			while (true)
			{
				var index = pendingRunResults.FindIndex(line => matches(line));

				if (index >= 0)
				{
					var result = pendingRunResults[index];
					pendingRunResults.RemoveAt(index);
					return result;
				}

				ThrowIfFailed();
				var left = deadline - DateTime.UtcNow;

				if (left <= TimeSpan.Zero)
					return null;

				Monitor.Wait(gate, left);
			}
		}
	}

	public string TakeRunResult(string runId)
	{
		lock (gate)
		{
			var index = pendingRunResults.FindIndex(line => line.Contains($" run={runId} "));

			if (index < 0)
				return null;

			var result = pendingRunResults[index];
			pendingRunResults.RemoveAt(index);
			return result;
		}
	}

	private static int ExpectedReplies(string command)
	{
		try
		{
			var tokens = Channel.Split(command);
			var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
			Channel.ParsePairs(tokens, 1, pairs, new List<string>());

			if (tokens.Count > 0 && tokens[0] == "run" && pairs.TryGetValue("device", out var devices) && devices.StartsWith('(') && devices.EndsWith(')'))
			{
				var count = devices[1..^1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;

				if (count == 0)
					throw new ArgumentException("A run device list must not be empty.", nameof(command));

				return count;
			}
		}
		catch (LabException)
		{
		}

		return 1;
	}

	private void Pump()
	{
		while (true)
		{
			var line = ReadLine();
			display?.Invoke(line);

			if (line.StartsWith("--- data", StringComparison.Ordinal))
			{
				ConsumeBlock(line);
				continue;
			}

			lock (gate)
			{
				if (IsRunResult(line))
					pendingRunResults.Add(line);
				else if (response != null && remaining > 0)
				{
					response.Add(line);

					if (line == "OK" || line.StartsWith("OK ") || line == "ERR" || line.StartsWith("ERR "))
					{
						if (line.StartsWith("ERR", StringComparison.Ordinal) && (stopOnError || !IsDeviceError(line)))
							remaining = 0;
						else
							remaining--;
					}
				}

				Monitor.PulseAll(gate);
			}
		}
	}

	private static bool IsDeviceError(string line)
	{
		var tokens = Channel.Split(line);

		return tokens.Count >= 3 && tokens[1].StartsWith("device=", StringComparison.Ordinal)
			&& tokens[2].StartsWith("code=", StringComparison.Ordinal);
	}

	private void ThrowIfFailed()
	{
		if (failure != null)
			failure.Throw();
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
				return line;
			}

			ReadMore();
		}
	}

	private void ConsumeBlock(string header)
	{
		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
		Channel.ParsePairs(Channel.Split(header), 2, pairs, new List<string>());

		if (!pairs.TryGetValue("bytes", out var text) || !int.TryParse(text, out var count) || count < 0)
			throw new IOException("Invalid data block length.");

		var decoder = Encoding.UTF8.GetDecoder();
		var remainingBytes = count;

		while (remainingBytes > 0)
		{
			if (buffer.Count == 0)
				ReadMore();

			var length = Math.Min(remainingBytes, buffer.Count);
			var bytes = buffer.Take(length).ToArray();
			buffer.RemoveRange(0, length);
			remainingBytes -= length;
			var chars = new char[Encoding.UTF8.GetMaxCharCount(length)];
			var decoded = decoder.GetChars(bytes, 0, bytes.Length, chars, 0, remainingBytes == 0);
			displayPayload?.Invoke(new string(chars, 0, decoded));
		}

		if (buffer.Count == 0)
			ReadMore();

		if (buffer[0] != (byte)'\n')
			throw new IOException("Invalid data block separator.");

		buffer.RemoveAt(0);

		var end = ReadLine();

		if (end != Channel.DataEnd)
			throw new IOException("Invalid data block end marker.");

		display?.Invoke(end);
	}

	private void ReadMore()
	{
		var chunk = new byte[8192];
		var read = stream.Read(chunk, 0, chunk.Length);

		if (read == 0)
			throw new IOException("The lab closed the connection.");

		buffer.AddRange(chunk.AsSpan(0, read).ToArray());
	}

	public void Dispose()
	{
		if (disposed)
			return;

		disposed = true;
		stream.Dispose();
	}
}
