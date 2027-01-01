// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Lab;

// One data block received from the lab (protocol 6).
public sealed record DataBlock(string Kind, string Device, string Run, string Format, string Name, byte[] Payload);

// One data block to upload to the lab (protocol 4.1): its
// kind and announced name, and the local file whose bytes are
// the payload (already compressed, when the upload is gzip -
// the transport itself is compression-agnostic).
public sealed record UploadBlock(string Kind, string Name, string SourcePath);

// The wire transport under the client surface: one stream, one
// background pump. The pump owns all reading; commands are
// sequential (Transact waits for its final response), and
// everything that is not a command's own traffic - feedback,
// run verdicts, data blocks - is raised as events. This is the
// multiplexing the client surface promises (spec 11.5): callers
// see separate logical channels; the wire stays one connection.
internal sealed class LabTransport : IDisposable
{
	private readonly Stream stream;
	private readonly List<byte> buffer = new List<byte>();
	private readonly object sendLock = new object();
	private readonly Thread pump;

	private TaskCompletionSource<List<string>> pending;
	private TaskCompletionSource<bool> pendingReady;
	private List<string> pendingLines;
	private Action<IReadOnlyList<string>> pendingCompleted;
	private volatile bool disposed;
	private bool closed;
	private readonly TaskCompletionSource closedCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	public LabTransport(Stream stream)
	{
		this.stream = stream;
		Greeting = ReadLine();
		pump = new Thread(Pump) { IsBackground = true, Name = "LabTransport" };
		pump.Start();
	}

	public string Greeting { get; }

	public Task Closed => closedCompletion.Task;

	// Lines that arrive outside a command's own response:
	// feedback, and run verdicts (which are OK/ERR lines too,
	// but belong to the run, not to whatever command is in
	// flight - the pump tells them apart by their result= field).
	public event Action<string> LineReceived;

	public event Action<DataBlock> BlockReceived;

	// A two-phase upload command (protocol 4.1): the command
	// line goes out, the lab's # ready (or an immediate final
	// ERR) comes back, then the blocks stream, then the final
	// response closes the command. Returns every line of the
	// exchange, like Transact.
	public List<string> Upload(string command, IReadOnlyList<UploadBlock> blocks)
	{
		var completion = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		lock (sendLock)
		{
			if (pending != null)
				throw new InvalidOperationException("Commands on one client are sequential; a command is already in flight.");

			pending = completion;
			pendingReady = ready;
			pendingLines = new List<string>();
			pendingCompleted = null;
			var bytes = Encoding.UTF8.GetBytes(command + "\n");
			stream.Write(bytes, 0, bytes.Length);
		}

		try
		{
			var first = Task.WhenAny(ready.Task, completion.Task).GetAwaiter().GetResult();

			if (first == completion.Task)
				return completion.Task.GetAwaiter().GetResult();

			foreach (var block in blocks)
				SendBlock(block);

			return completion.Task.GetAwaiter().GetResult();
		}
		finally
		{
			lock (sendLock)
				pendingReady = null;
		}
	}

	private void SendBlock(UploadBlock block)
	{
		var info = new FileInfo(block.SourcePath);
		var header = Encoding.UTF8.GetBytes(Channel.DataHeader(block.Kind, null, null, null, info.Length, block.Name) + "\n");
		stream.Write(header, 0, header.Length);

		using (var file = File.OpenRead(block.SourcePath))
			file.CopyTo(stream);

		// The framing rule (protocol 6): exactly one newline
		// separates the payload from the end marker.
		stream.WriteByte((byte)'\n');
		var end = Encoding.UTF8.GetBytes(Channel.DataEnd + "\n");
		stream.Write(end, 0, end.Length);
	}

	// completed runs on the pump thread with the whole reply, before
	// any later line is raised: the one place to order a reply
	// against the events that follow it.
	public List<string> Transact(string command, Action<IReadOnlyList<string>> completed = null)
	{
		var completion = new TaskCompletionSource<List<string>>(TaskCreationOptions.RunContinuationsAsynchronously);

		lock (sendLock)
		{
			if (pending != null)
				throw new InvalidOperationException("Commands on one client are sequential; a command is already in flight.");

			// With the pump gone nothing would ever answer.
			if (closed)
				throw new IOException("The connection to the lab closed.");

			pending = completion;
			pendingLines = new List<string>();
			pendingCompleted = completed;

			var bytes = Encoding.UTF8.GetBytes(command + "\n");
			stream.Write(bytes, 0, bytes.Length);
		}

		return completion.Task.GetAwaiter().GetResult();
	}

	private void Pump()
	{
		try
		{
			while (!disposed)
			{
				var line = ReadLine();

				if (line == null)
					return;

				if (line.StartsWith("--- data"))
				{
					BlockReceived?.Invoke(ReadBlock(line));
					continue;
				}

				var isVerdict = line.Contains(" result=") && (line.StartsWith("OK ") || line.StartsWith("ERR "));

				if (isVerdict)
				{
					LineReceived?.Invoke(line);
					continue;
				}

				TaskCompletionSource<List<string>> toComplete = null;
				List<string> consumed = null;
				Action<IReadOnlyList<string>> completed = null;

				lock (sendLock)
				{
					if (pending != null)
					{
						pendingLines.Add(line);

						if (line == "# ready")
							pendingReady?.TrySetResult(true);

						if (line.StartsWith("* "))
							LineReceived?.Invoke(line);

						if (line.StartsWith("OK") || line.StartsWith("ERR"))
						{
							toComplete = pending;
							consumed = pendingLines;
							completed = pendingCompleted;
							pending = null;
							pendingLines = null;
						}
					}
				}

				if (toComplete != null)
				{
					try
					{
						completed?.Invoke(consumed);
						toComplete.TrySetResult(consumed);
					}
					catch (Exception exception)
					{
						toComplete.TrySetException(exception);
					}
				}
				else if (pending == null)
				{
					LineReceived?.Invoke(line);
				}
			}
		}
		catch (Exception)
		{
			// The stream closed; pending callers fail below.
		}
		finally
		{
			lock (sendLock)
			{
				closed = true;
				pending?.TrySetException(new IOException("The connection to the lab closed."));
				pending = null;
			}

			closedCompletion.TrySetResult();
		}
	}

	private DataBlock ReadBlock(string header)
	{
		// The header is protocol text: the same quoting rules
		// as every other line (Channel.Split), and the byte
		// count is a long - a block is not capped at 2 GB by
		// the parse, only by this client's in-memory payload.
		var tokens = Channel.Split(header);
		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
		Channel.ParsePairs(tokens, 2, pairs, new List<string>());
		var bytes = pairs.TryGetValue("bytes", out var bytesText) && long.TryParse(bytesText, out var parsed) ? parsed : 0;

		if (bytes > int.MaxValue)
			throw new IOException($"A data block of {bytes} bytes exceeds what this client buffers in memory.");

		var payload = ReadExact((int)bytes);

		// Exactly one separator newline, then the end marker.
		ReadExact(1);
		var end = ReadLine();

		if (end != null && !end.StartsWith("--- end"))
			throw new IOException($"A data block from the lab did not end with its end marker (got \"{end}\").");

		return new DataBlock(
			pairs.TryGetValue("kind", out var kind) ? kind : "",
			pairs.TryGetValue("device", out var device) ? device : null,
			pairs.TryGetValue("run", out var run) ? run : null,
			pairs.TryGetValue("format", out var format) ? format : null,
			pairs.TryGetValue("name", out var name) ? name : null,
			payload);
	}

	private byte[] ReadExact(int count)
	{
		while (buffer.Count < count)
		{
			var chunk = new byte[8192];
			var read = stream.Read(chunk, 0, chunk.Length);

			if (read == 0)
				throw new IOException("The lab closed the connection mid-block.");

			buffer.AddRange(chunk.AsSpan(0, read).ToArray());
		}

		var result = buffer.Take(count).ToArray();
		buffer.RemoveRange(0, count);
		return result;
	}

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

			var chunk = new byte[8192];
			var read = stream.Read(chunk, 0, chunk.Length);

			if (read == 0)
				return null;

			buffer.AddRange(chunk.AsSpan(0, read).ToArray());
		}
	}

	public void Dispose()
	{
		disposed = true;
		stream?.Dispose();
	}
}
