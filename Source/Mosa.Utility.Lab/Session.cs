// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;

namespace Mosa.Utility.Lab;

// One client connection. Owns the send lock (all lines and data
// blocks for this connection are serialized through it), the
// session's selected target, and its activity timestamp. Selection
// and device ownership die with the connection (spec 15.2).
public sealed class Session : IDisposable
{
	// The host owns the session, never the reverse.
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The host owns its sessions; a session must never dispose the host.")]
	private readonly LabHost host;

	private readonly IDisposable connection;
	private readonly Stream stream;
	private readonly WireReader wire;
	private readonly object sendLock = new object();

	private int disposeState;

	private bool disposed => Volatile.Read(ref disposeState) != 0;

	internal Session(LabHost host, TcpClient client, int id)
		: this(host, client.GetStream(), client, id)
	{
	}

	// A session over any stream transport - a TCP connection, or
	// the in-memory pipe a startup script runs on.
	internal Session(LabHost host, Stream stream, IDisposable connection, int id)
	{
		this.host = host;
		this.connection = connection;
		Id = id;

		this.stream = stream;
		wire = new WireReader(stream);
		LastActivity = DateTimeOffset.Now;
	}

	public int Id { get; }

	// The client has disconnected; its runs may then be aborted by others.
	internal bool Ended => disposed;

	public Device Selected { get; internal set; }

	// Devices this session follows (protocol 5.8): their events
	// arrive here without any lease or ownership.
	private readonly HashSet<Device> following = new HashSet<Device>();
	private readonly Dictionary<string, string> serialModes = new Dictionary<string, string>(StringComparer.Ordinal);
	private readonly object subscriptionsLock = new object();

	public bool IsFollowing(Device device)
	{
		lock (subscriptionsLock)
			return following.Contains(device);
	}

	public void SetFollowing(Device device, bool on)
	{
		lock (subscriptionsLock)
		{
			if (on)
				following.Add(device);
			else
				following.Remove(device);
		}
	}

	public IReadOnlyCollection<Device> Following
	{
		get
		{
			lock (subscriptionsLock)
				return following.ToArray();
		}
	}

	// This client's streaming mode for a device (protocol 5.9).
	public string SerialModeFor(Device device)
	{
		lock (subscriptionsLock)
			return serialModes.TryGetValue(device.Name, out var mode) ? mode : "milestones";
	}

	public void SetSerialMode(Device device, string mode)
	{
		lock (subscriptionsLock)
			serialModes[device.Name] = mode;
	}

	public DateTimeOffset LastActivity { get; private set; }

	internal void Touch() => LastActivity = DateTimeOffset.Now;

	public void SendLine(string line)
	{
		var bytes = System.Text.Encoding.UTF8.GetBytes(line + "\n");

		lock (sendLock)
		{
			if (disposed)
				return;

			stream.Write(bytes, 0, bytes.Length);
		}
	}

	public void SendFeedback(string text) => SendLine("* " + text);

	public void SendData(string kind, string device, string run, string format, ReadOnlySpan<byte> data)
	{
		var header = System.Text.Encoding.UTF8.GetBytes(Channel.DataHeader(kind, device, run, format, data.Length) + "\n");
		var end = System.Text.Encoding.UTF8.GetBytes(Channel.DataEnd + "\n");

		lock (sendLock)
		{
			if (disposed)
				return;

			stream.Write(header, 0, header.Length);
			stream.Write(data);

			// The framing rule (protocol 6): exactly one
			// newline separates the payload from the end
			// marker, whatever the payload's last byte is.
			stream.WriteByte((byte)'\n');
			stream.Write(end, 0, end.Length);
		}
	}

	public async Task RunAsync()
	{
		try
		{
			// Connect-back (spec 14.3): a guest's first line is
			// its run token. The wire reader never loses bytes
			// past that line: anything it buffered is handed to
			// the conduit, so the check can happen here, on the
			// first line read, without a separate raw path.
			var first = await wire.ReadLineAsync();
			first = first?.Trim();

			if (first != null && host.Talkback != null && TalkbackListener.IsTokenShape(first)
				&& host.Talkback.TryClaimTcp(first, WriteRawToGuest, out var talkbackRun))
			{
				await RunTalkbackConduit(talkbackRun);
				return;
			}

			if (first != null)
				await DispatchLineAsync(first);

			while (true)
			{
				var line = await wire.ReadLineAsync();

				if (line == null)
					break;

				await DispatchLineAsync(line);
			}
		}
		catch (IOException)
		{
			// The client went away; teardown below is the response.
		}
		catch (ObjectDisposedException)
		{
			// The lab is shutting down.
		}
		catch (Exception exception)
		{
			// A dispatch failure must not kill the connection
			// silently (protocol 8: internal errors are reported,
			// the lab survives); the trace goes to the lab log.
			host.Log.Write("session", $"session {Id} died on an unhandled error: {exception}");
		}
		finally
		{
			Dispose();
		}
	}

	private async Task DispatchLineAsync(string line)
	{
		line = StripTelnet(line);

		if (line.Length == 0)
			return;

		Touch();
		await host.DispatchAsync(this, line);
	}

	// One uploaded data block (protocol 4.1/6): the counted
	// header line, exactly bytes= payload bytes - decompressed
	// on the way when the upload announced gzip - streamed to a
	// temporary file, then the end marker. The caller files the
	// temp; a connection that dies mid-block leaves nothing
	// behind but the temp, which the caller deletes.
	public async Task<IncomingBlock> ReadBlockAsync(bool gzip)
	{
		var headerLine = await wire.ReadLineAsync()
			?? throw new EndOfStreamException("The connection closed before a data block arrived.");

		if (!headerLine.StartsWith("--- data"))
			throw new LabException("bad-command", $"Expected a data block, got: {headerLine}");

		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
		var bare = new List<string>();
		Channel.ParsePairs(Channel.Split(headerLine), 2, pairs, bare);

		if (!pairs.TryGetValue("kind", out var kind) || !pairs.TryGetValue("bytes", out var bytesText)
			|| !long.TryParse(bytesText, out var bytes) || bytes < 0)
			throw new LabException("bad-command", $"A data block header needs kind= and a non-negative bytes=: {headerLine}");

		pairs.TryGetValue("name", out var name);

		var tempPath = Path.Combine(Path.GetTempPath(), "mosa-lab-block-" + Guid.NewGuid().ToString("N"));

		try
		{
			await using var file = File.Create(tempPath);

			if (gzip)
			{
				await using var exact = new ExactStream(wire, bytes);
				await using var decompressor = new System.IO.Compression.GZipStream(exact, System.IO.Compression.CompressionMode.Decompress);
				await decompressor.CopyToAsync(file);
			}
			else
			{
				await wire.ReadExactAsync(bytes, file);
			}
		}
		catch
		{
			File.Delete(tempPath);
			throw;
		}

		var separator = new byte[1];

		if (await wire.ReadSomeAsync(separator) != 1 || separator[0] != (byte)'\n')
		{
			File.Delete(tempPath);
			throw new LabException("bad-command", "A data block's payload was not followed by its separator newline.");
		}

		var end = await wire.ReadLineAsync();

		if (end != Channel.DataEnd)
		{
			File.Delete(tempPath);
			throw new LabException("bad-command", "A data block did not end with its end marker.");
		}

		return new IncomingBlock(kind, name, tempPath, new FileInfo(tempPath).Length);
	}

	// A data block whose payload is a file on the lab's
	// filesystem (image retrieval, protocol 4.2): streamed
	// under the send lock, never buffered whole.
	public void SendDataFromFile(string kind, string device, string name, string path)
	{
		var info = new FileInfo(path);
		var header = System.Text.Encoding.UTF8.GetBytes(Channel.DataHeader(kind, device, null, null, info.Length, name) + "\n");
		var end = System.Text.Encoding.UTF8.GetBytes(Channel.DataEnd + "\n");

		lock (sendLock)
		{
			if (disposed)
				return;

			stream.Write(header, 0, header.Length);

			using (var file = File.OpenRead(path))
				file.CopyTo(stream);

			stream.WriteByte((byte)'\n');
			stream.Write(end, 0, end.Length);
		}
	}

	// The claimed connection's life after the token: raw bytes
	// to the run until the guest goes away.
	private async Task RunTalkbackConduit(Run run)
	{
		var buffer = new byte[8192];

		try
		{
			int read;

			while ((read = await wire.ReadSomeAsync(buffer)) > 0)
				host.Talkback.FeedTcp(run, buffer.AsSpan(0, read).ToArray());
		}
		catch (IOException)
		{
			// The guest went away; the run ends by its own rules.
		}
		finally
		{
			host.Talkback.ReleaseTcp(run);
		}
	}

	// Raw bytes back to a claimed guest (the send path for a
	// tcp-bound connect-back stream).
	internal void WriteRawToGuest(byte[] data)
	{
		lock (sendLock)
		{
			if (disposed)
				return;

			stream.Write(data, 0, data.Length);
		}
	}

	// Telnet clients open with IAC negotiation bytes; the protocol
	// tolerates them (protocol 1.1). Strip IAC sequences at the
	// line level: IAC IAC is a literal, IAC <cmd> <option> is three
	// characters, IAC <other> is two.
	private static string StripTelnet(string line)
	{
		if (line.IndexOf('\u00ff') < 0)
			return line;

		var builder = new System.Text.StringBuilder();

		for (var i = 0; i < line.Length; i++)
		{
			if (line[i] != '\u00ff')
			{
				builder.Append(line[i]);
				continue;
			}

			if (i + 1 >= line.Length)
				break;

			var command = line[i + 1];

			if (command == '\u00ff')
			{
				builder.Append('\u00ff');
				i++;
			}
			else if (command >= '\u00fb' && command <= '\u00fe')
			{
				i += 2;
			}
			else
			{
				i++;
			}
		}

		return builder.ToString();
	}

	public void Dispose()
	{
		if (Interlocked.Exchange(ref disposeState, 1) != 0)
			return;

		host.ReleaseSession(this);
		stream.Dispose();
		connection.Dispose();
	}
}

// One data block received from a client: its header fields and
// the temporary file its (decompressed) payload was streamed
// to. The receiver owns the temp file.
public sealed record IncomingBlock(string Kind, string Name, string TempPath, long FiledBytes);
