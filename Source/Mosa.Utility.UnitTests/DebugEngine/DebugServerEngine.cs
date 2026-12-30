// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Pipes;

namespace Mosa.Utility.UnitTests.DebugEngine;

public delegate void CallBack(Stream source, int id, ulong value);

public sealed class DebugServerEngine
{
	private Stream stream;
	private long connectionGeneration;
	private readonly object transportLock = new();

	private readonly List<byte> SendBuffer = new(2048);

	private sealed class ReceiveState(Stream source, bool synchronized)
	{
		public readonly Stream Source = source;
		public readonly byte[] Data = new byte[2000];
		public readonly byte[] Frame = new byte[12];
		public int Length;
		public bool Synchronized = synchronized;
	}

	private readonly bool synchronizeStartup;
	private readonly bool synchronizeX86Startup;
	private readonly byte[] readyMarker;
	private readonly Queue<(byte[] Data, int LastId)> pendingBatches = new();
	private int activeBatchLastId;
	private long receivedBytes;
	private string receiveError;
	private static readonly byte[] ReadyMarker = [0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x36, 0x34];
	private static readonly byte[] X86ReadyMarker = [0, 0, 0, 0, 0x4D, 0x4F, 0x55, 0x4E, 0x49, 0x54, 0x33, 0x32];

	private CallBack Dispatch;

	public string ReceiveDiagnostics => $"Received serial bytes: {Interlocked.Read(ref receivedBytes)}; receive error: {receiveError ?? "none"}.";

	public long ConnectionGeneration => Interlocked.Read(ref connectionGeneration);

	public Stream Stream
	{
		get => stream;
		set
		{
			lock (transportLock)
			{
				stream = value;
				Interlocked.Increment(ref connectionGeneration);
				pendingBatches.Clear();
				activeBatchLastId = 0;
				Interlocked.Exchange(ref receivedBytes, 0);
				receiveError = null;

				if (IsConnected)
				{
					var state = new ReceiveState(stream, !synchronizeStartup && !synchronizeX86Startup);
					stream.BeginRead(state.Data, 0, state.Data.Length, ReadAsyncCallback, state);
				}
			}
		}
	}

	public DebugServerEngine(bool synchronizeStartup = false, bool synchronizeX86Startup = false)
	{
		this.synchronizeStartup = synchronizeStartup;
		this.synchronizeX86Startup = synchronizeX86Startup;
		readyMarker = synchronizeX86Startup ? X86ReadyMarker : ReadyMarker;
	}

	public void SendReadyRequest()
	{
		lock (transportLock)
		{
			if (IsConnected)
				stream.Write(new byte[5]);
		}
	}

	public void Disconnect()
	{
		lock (transportLock)
		{
			var oldStream = stream;
			stream = null;
			Interlocked.Increment(ref connectionGeneration);
			pendingBatches.Clear();
			activeBatchLastId = 0;
			oldStream?.Close();
		}
	}

	public void SetDispatch(CallBack dispatch)
	{
		Dispatch = dispatch;
	}

	public bool Send(List<UnitTest> unittests)
	{
		if (unittests.Count == 0)
			return true;

		lock (transportLock)
		{
			if (!IsConnected)
				return false;

			SendBuffer.Clear();

			if (synchronizeStartup)
			{
				Send(0);
				Send((byte)4);
				Send(unittests.Count);
			}

			foreach (var unittest in unittests)
			{
				Send(unittest.UnitTestID);
				Send((byte)(unittest.SerializedUnitTest.Count * 4));

				foreach (var b in unittest.SerializedUnitTest)
				{
					Send(b);
				}
			}

			if (synchronizeStartup)
			{
				pendingBatches.Enqueue((SendBuffer.ToArray(), unittests[^1].UnitTestID));
				SendNextBatch();
			}
			else
			{
				stream.Write(SendBuffer.ToArray());
			}

			return true;
		}
	}

	private void SendNextBatch()
	{
		// Polling guests cannot receive while executing; the final response releases the next batch.
		if (activeBatchLastId != 0 || pendingBatches.Count == 0 || !IsConnected)
			return;

		var batch = pendingBatches.Dequeue();
		activeBatchLastId = batch.LastId;
		stream.Write(batch.Data);
	}

	private void Send(byte b)
	{
		SendBuffer.Add(b);
	}

	private void Send(int i)
	{
		Send((byte)(i & 0xFF));
		Send((byte)(i >> 8 & 0xFF));
		Send((byte)(i >> 16 & 0xFF));
		Send((byte)(i >> 24 & 0xFF));
	}

	public bool IsConnected
	{
		get
		{
			lock (transportLock)
			{
				if (stream is NamedPipeClientStream pipe)
					return pipe.IsConnected;

				if (stream is DebugNetworkStream network)
					return network.IsConnected;

				return false;
			}
		}
	}

	private void Push(ReceiveState state, byte b)
	{
		if (!state.Synchronized && state.Length == state.Frame.Length)
		{
			Array.Copy(state.Frame, 1, state.Frame, 0, state.Frame.Length - 1);
			state.Length--;
		}

		state.Frame[state.Length++] = b;

		if (state.Length == 12)
		{
			var firstReadyMarker = !state.Synchronized;
			if (firstReadyMarker)
			{
				if (!state.Frame.AsSpan().SequenceEqual(readyMarker))
					return;
				state.Synchronized = true;
			}

			if (state.Frame.AsSpan().SequenceEqual(readyMarker))
			{
				lock (transportLock)
				{
					if (state.Source != stream)
						return;
					SendReadyRequest();
				}
			}

			var id = (state.Frame[3] << 24) | (state.Frame[2] << 16) | (state.Frame[1] << 8) | state.Frame[0];
			var data = 0ul;

			for (var i = 7; i >= 0; i--)
				data = (data << 8) | state.Frame[i + 4];

			state.Length = 0;

			Dispatch.Invoke(state.Source, id, data);

			if (synchronizeStartup && id != 0)
			{
				lock (transportLock)
				{
					if (state.Source == stream && id == activeBatchLastId)
					{
						activeBatchLastId = 0;
						SendNextBatch();
					}
				}
			}
		}
	}

	private void ReadAsyncCallback(IAsyncResult ar)
	{
		var state = (ReceiveState)ar.AsyncState;
		var readStream = state.Source;
		try
		{
			var bytes = readStream.EndRead(ar);
			if (readStream != stream)
				return;

			if (bytes == 0)
			{
				ClearConnection(readStream, "Serial stream closed by the guest.");
				return;
			}

			Interlocked.Add(ref receivedBytes, bytes);

			for (var i = 0; i < bytes && readStream == stream; i++)
				Push(state, state.Data[i]);

			if (readStream == stream)
				readStream.BeginRead(state.Data, 0, state.Data.Length, ReadAsyncCallback, state);
		}
		catch (IOException ex)
		{
			ClearConnection(readStream, ex.Message);
		}
		catch (ObjectDisposedException ex)
		{
			ClearConnection(readStream, ex.Message);
		}
	}

	private void ClearConnection(Stream source, string error)
	{
		lock (transportLock)
		{
			if (source == stream)
			{
				receiveError = error;
				stream = null;
			}
		}
	}
}
