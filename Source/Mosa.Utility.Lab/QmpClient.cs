// Copyright (c) MOSA Project. Licensed under the New BSD License.

// Adapted from Mosa.Utility.UnitTests/QemuBootMonitor.cs (spec 21.1:
// copy in, don't call into): the lab listens on loopback and QEMU
// connects to it, exactly as MOSA's own unit-test monitor does.

using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Mosa.Utility.Lab;

// One QMP connection to one QEMU child. QMP is how the lab holds
// a QEMU device: status, monitor passthrough, powerdown, reset,
// and quit all travel here (spec 11.2/11.5). Async events (SHUTDOWN,
// RESET, STOP) surface through EventReceived.
public sealed class QmpClient : IDisposable
{
	private readonly TcpListener tcpListener;
	private readonly Socket unixListener;
	private readonly string socketPath;
	private readonly object sendLock = new object();

	private Socket client;
	private StreamReader reader;
	private StreamWriter writer;
	private Task readLoop;
	private volatile bool disposed;
	private volatile bool ready;
	private bool connectionClosed;

	// With a socket path, the transport is a Unix domain socket
	// inside the device's instance folder (the spec's own model:
	// instance.txt records the QMP socket path, and reconciliation
	// probes it). Without one, it is the loopback-TCP form
	// QemuBootMonitor uses - the Windows path.
	public QmpClient(string socketPath = null)
	{
		this.socketPath = socketPath;

		if (socketPath != null)
		{
			if (File.Exists(socketPath))
				File.Delete(socketPath);

			unixListener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
			unixListener.Bind(new UnixDomainSocketEndPoint(socketPath));
			unixListener.Listen(1);
		}
		else
		{
			tcpListener = new TcpListener(IPAddress.Loopback, 0);
			tcpListener.Start();
			Port = ((IPEndPoint)tcpListener.LocalEndpoint).Port;
		}
	}

	public int Port { get; }

	public bool Connected => ready && client != null && client.Connected;

	public event Action<string> EventReceived;

	// The -qmp argument for the QEMU command line.
	// QEMU connects to the lab's listener in both forms (client
	// mode): the lab is always the server, QEMU always dials in.
	public string Argument => socketPath != null ? $"unix:{socketPath}" : $"tcp:127.0.0.1:{Port}";

	public string EndpointDescription => socketPath ?? $"tcp:127.0.0.1:{Port}";

	public async Task AcceptAsync(TimeSpan timeout)
	{
		using var cancel = new CancellationTokenSource(timeout);

		NetworkStream stream;

		if (unixListener != null)
		{
			client = await unixListener.AcceptAsync(cancel.Token);
			stream = new NetworkStream(client, true);
		}
		else
		{
			var tcp = await tcpListener.AcceptTcpClientAsync(cancel.Token);
			client = tcp.Client;
			stream = tcp.GetStream();
		}

		reader = new StreamReader(stream);
		writer = new StreamWriter(stream) { AutoFlush = true };

		var greetingLine = await reader.ReadLineAsync(cancel.Token).ConfigureAwait(false)
			?? throw new IOException("QMP closed the connection.");
		using var greeting = JsonDocument.Parse(greetingLine);

		if (!greeting.RootElement.TryGetProperty("QMP", out _))
			throw new IOException("QEMU monitor did not send a QMP greeting.");

		// The read loop fulfills Execute's pending calls, so it
		// starts before the capabilities handshake.
		readLoop = ReadEventsAsync();
		await ExecuteCoreAsync("qmp_capabilities", null, true).WaitAsync(cancel.Token).ConfigureAwait(false);

		lock (sendLock)
		{
			if (disposed || connectionClosed)
				throw new IOException("QMP connection closed during capability negotiation.");

			ready = true;
		}
	}

	// After the handshake, Execute is called from the read loop's
	// own replies as well as from commands; the read loop therefore
	// owns all reads, and Execute waits on per-call completions.
	private readonly Dictionary<int, TaskCompletionSource<JsonDocument>> pending = new Dictionary<int, TaskCompletionSource<JsonDocument>>();

	private int nextId;

	public string Execute(string command, Dictionary<string, string> arguments = null)
		=> ExecuteAsync(command, arguments).GetAwaiter().GetResult();

	internal Task<string> ExecuteAsync(string command, Dictionary<string, string> arguments = null)
		=> ExecuteCoreAsync(command, arguments, false);

	private async Task<string> ExecuteCoreAsync(string command, Dictionary<string, string> arguments, bool negotiating)
	{
		var id = Interlocked.Increment(ref nextId);
		var completion = new TaskCompletionSource<JsonDocument>(TaskCreationOptions.RunContinuationsAsynchronously);
		var payload = new Dictionary<string, object> { ["execute"] = command, ["id"] = id };

		if (arguments != null)
			payload["arguments"] = arguments;

		lock (sendLock)
		{
			if (disposed || writer == null || (!negotiating && !ready))
				throw new IOException("QMP is not ready.");

			lock (pending)
				pending[id] = completion;

			try
			{
				writer.WriteLine(JsonSerializer.Serialize(payload));
			}
			catch
			{
				lock (pending)
					pending.Remove(id);

				throw;
			}
		}

		using var message = await completion.Task.ConfigureAwait(false);

		if (message.RootElement.TryGetProperty("error", out var error))
			throw new IOException($"QMP command '{command}' failed: {error}");

		var result = message.RootElement.GetProperty("return");

		return result.ValueKind == JsonValueKind.String ? result.GetString() : result.GetRawText();
	}

	private async Task ReadEventsAsync()
	{
		try
		{
			while (!disposed)
			{
				var line = await reader.ReadLineAsync().ConfigureAwait(false);

				if (line == null)
					return;

				var message = JsonDocument.Parse(line);

				if (message.RootElement.TryGetProperty("event", out var eventName))
				{
					EventReceived?.Invoke(eventName.GetString());
					message.Dispose();
					continue;
				}

				if (message.RootElement.TryGetProperty("id", out var idElement) && idElement.TryGetInt32(out var id))
				{
					TaskCompletionSource<JsonDocument> completion;

					lock (pending)
					{
						if (!pending.Remove(id, out completion))
							continue;
					}

					completion.TrySetResult(message);
					continue;
				}

				message.Dispose();
			}
		}
		catch (Exception)
		{
			// Connection closed or the client went away.
		}
		finally
		{
			lock (sendLock)
			{
				connectionClosed = true;
				ready = false;
			}

			FailPending();
		}
	}

	private void FailPending()
	{
		lock (pending)
		{
			foreach (var completion in pending.Values)
				completion.TrySetException(new IOException("QMP connection closed."));

			pending.Clear();
		}
	}

	public string SendHumanMonitorCommand(string commandLine)
		=> Execute("human-monitor-command", new Dictionary<string, string> { ["command-line"] = commandLine });

	public void SystemPowerdown() => Execute("system_powerdown");

	public void SystemReset() => Execute("system_reset");

	public void Quit() => Execute("quit");

	public string QueryStatus() => Execute("query-status");

	public void Dispose()
	{
		lock (sendLock)
		{
			disposed = true;
			ready = false;
		}

		FailPending();
		tcpListener?.Stop();
		tcpListener?.Dispose();
		unixListener?.Dispose();
		reader?.Dispose();
		writer?.Dispose();
		client?.Dispose();

		if (socketPath != null && File.Exists(socketPath))
			File.Delete(socketPath);
	}
}
