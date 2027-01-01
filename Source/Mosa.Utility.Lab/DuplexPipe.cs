// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;

namespace Mosa.Utility.Lab;

// An in-memory, full-duplex byte pipe: two stream ends where
// bytes written to one are read from the other. It carries the
// local session a startup script runs on (ScriptRunner), so
// scripting the lab never depends on the host's network policy
// for loopback TCP - the protocol spoken over it is identical
// either way; only the transport differs.
public sealed class DuplexPipe
{
	public DuplexPipe()
	{
		var client = new End();
		var server = new End();
		client.Peer = server;
		server.Peer = client;
		ClientEnd = client;
		ServerEnd = server;
	}

	public Stream ClientEnd { get; }

	public Stream ServerEnd { get; }

	private sealed class End : Stream
	{
		// Never disposed directly: the peer signals completion on
		// it (CompleteAdding) possibly after this end is gone.
		[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The peer end completes this collection during its own disposal; disposing it here races that signal.")]
		private readonly BlockingCollection<byte[]> inbox = new BlockingCollection<byte[]>();

		private byte[] current;
		private int offset;
		private bool disposed;

		public End Peer { get; set; }

		public override bool CanRead => true;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			if (disposed)
				throw new ObjectDisposedException(nameof(DuplexPipe));

			var copy = new byte[count];
			Array.Copy(buffer, offset, copy, 0, count);
			Peer.inbox.Add(copy);
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			while (true)
			{
				if (current == null)
				{
					if (!inbox.TryTake(out current, System.Threading.Timeout.Infinite))
						return 0;

					this.offset = 0;
				}

				var read = Math.Min(count, current.Length - this.offset);
				Array.Copy(current, this.offset, buffer, offset, read);
				this.offset += read;

				if (this.offset == current.Length)
					current = null;

				return read;
			}
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (!disposed)
			{
				disposed = true;

				// The peer's reads end (EOF) once its queue drains.
				Peer.inbox.CompleteAdding();
			}

			base.Dispose(disposing);
		}
	}
}
