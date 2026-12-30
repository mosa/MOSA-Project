// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Lab;

// Buffered reading over a session's stream. Text lines and
// counted binary payloads share one buffer, so a data block's
// bytes are never swallowed by a line reader's lookahead - the
// reason this exists instead of a StreamReader (a StreamReader
// buffers past the newline it returns, which would eat the
// first bytes of any block that follows the line).
internal sealed class WireReader
{
	private readonly Stream stream;
	private readonly byte[] buffer = new byte[8192];
	private int position;
	private int length;

	public WireReader(Stream stream) => this.stream = stream;

	private async Task<bool> FillAsync()
	{
		if (position < length)
			return true;

		position = 0;
		length = await stream.ReadAsync(buffer, 0, buffer.Length);
		return length > 0;
	}

	// The next line without its terminator, or null at a clean
	// end of stream. A trailing CR is stripped.
	public async Task<string> ReadLineAsync()
	{
		var bytes = new List<byte>();

		while (true)
		{
			if (position >= length && !await FillAsync())
				return bytes.Count == 0 ? null : Decode(bytes);

			while (position < length)
			{
				var value = buffer[position++];

				if (value == (byte)'\n')
					return Decode(bytes);

				bytes.Add(value);

				if (bytes.Count > 65536)
					throw new IOException("A protocol line exceeded 64 KB.");
			}
		}
	}

	private static string Decode(List<byte> bytes)
	{
		if (bytes.Count > 0 && bytes[^1] == (byte)'\r')
			bytes.RemoveAt(bytes.Count - 1);

		return Encoding.UTF8.GetString(bytes.ToArray());
	}

	// Copy exactly count bytes to the sink (a data block's
	// payload, streamed - never buffered whole).
	public async Task ReadExactAsync(long count, Stream sink)
	{
		var remaining = count;

		while (remaining > 0)
		{
			if (position >= length && !await FillAsync())
				throw new EndOfStreamException("The connection closed inside a data block.");

			var take = (int)Math.Min(remaining, length - position);
			await sink.WriteAsync(buffer, position, take);
			position += take;
			remaining -= take;
		}
	}

	// One raw chunk, buffered bytes first - the connect-back
	// conduit reads through this so bytes the line reader
	// buffered past the token line are not lost.
	public async Task<int> ReadSomeAsync(byte[] target) => await ReadSomeBoundedAsync(target, target.Length);

	// One raw chunk of at most max bytes. Counted readers
	// (a data block's payload) must never pull past their
	// boundary: bytes beyond it belong to the framing that
	// follows, and a chunk read that swallows them loses
	// them to the session.
	public async Task<int> ReadSomeBoundedAsync(byte[] target, int max)
	{
		if (position < length)
		{
			var take = Math.Min(Math.Min(target.Length, max), length - position);
			Array.Copy(buffer, position, target, 0, take);
			position += take;
			return take;
		}

		return await stream.ReadAsync(target, 0, Math.Min(target.Length, max));
	}
}

// A read-only stream over exactly count bytes of a WireReader:
// lets a decompressor pull a block's payload without ever
// reading into the next line.
internal sealed class ExactStream : Stream
{
	private readonly WireReader wire;
	private readonly byte[] chunk = new byte[8192];
	private long remaining;
	private int chunkPosition;
	private int chunkLength;

	public ExactStream(WireReader wire, long count)
	{
		this.wire = wire;
		remaining = count;
	}

	public override async Task<int> ReadAsync(byte[] target, int offset, int count, CancellationToken cancellationToken)
	{
		if (remaining == 0)
			return 0;

		if (chunkPosition >= chunkLength)
		{
			chunkLength = await wire.ReadSomeBoundedAsync(chunk, (int)Math.Min(chunk.Length, remaining));
			chunkPosition = 0;

			if (chunkLength == 0)
				throw new EndOfStreamException("The connection closed inside a data block.");
		}

		var take = (int)Math.Min(Math.Min(count, remaining), chunkLength - chunkPosition);
		Array.Copy(chunk, chunkPosition, target, offset, take);
		chunkPosition += take;
		remaining -= take;
		return take;
	}

	public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count).GetAwaiter().GetResult();

	public override bool CanRead => true;

	public override bool CanSeek => false;

	public override bool CanWrite => false;

	public override long Length => throw new NotSupportedException();

	public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

	public override void Flush()
	{
	}

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
