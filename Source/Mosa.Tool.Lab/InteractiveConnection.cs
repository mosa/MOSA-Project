// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal sealed class InteractiveConnection : IDisposable
{
	private readonly string host;
	private readonly int port;
	private readonly bool exitOnDisconnect;

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The caller owns the console input.")]
	private readonly TextReader input;

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The caller owns the console output.")]
	private readonly TextWriter output;

	private readonly Func<string, string> translate;
	private readonly Func<string, bool> onLine;
	private readonly Func<string> selectedTarget;
	private readonly TimeSpan retryInterval;
	private readonly TimeSpan startupWait;
	private readonly TimeSpan connectionTimeout;

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The background reader may still be completing after disposal.")]
	private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

	private readonly object outputLock = new object();
	private readonly TaskCompletionSource disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The background reader may still use the cancellation token after disposal.")]
	private readonly CancellationTokenSource stop = new CancellationTokenSource();

	private TcpClient client;

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The owning TCP client closes the writer's network stream.")]
	private StreamWriter writer;

	private bool connectedBefore;
	private bool outageReported;

	public InteractiveConnection(string host, int port, bool exitOnDisconnect, TextReader input, TextWriter output,
		Func<string, string> translate, Func<string, bool> onLine, Func<string> selectedTarget, TimeSpan? retryInterval = null,
		TimeSpan? startupWait = null, TimeSpan? connectionTimeout = null)
	{
		this.host = host;
		this.port = port;
		this.exitOnDisconnect = exitOnDisconnect;
		this.input = input;
		this.output = output;
		this.translate = translate;
		this.onLine = onLine;
		this.selectedTarget = selectedTarget;
		this.retryInterval = retryInterval ?? TimeSpan.FromSeconds(3);
		this.startupWait = startupWait ?? TimeSpan.FromSeconds(5);
		this.connectionTimeout = connectionTimeout ?? TimeSpan.FromSeconds(2);
	}

	public async Task<int> RunAsync()
	{
		var deadline = System.Diagnostics.Stopwatch.StartNew();

		while (!await EnsureConnectedAsync(stop.Token))
		{
			if (deadline.Elapsed >= startupWait)
			{
				WriteLine("(service startup timed out)");
				return 2;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(200), stop.Token);
		}

		var retry = RetryAsync(stop.Token);

		try
		{
			while (true)
			{
				var target = selectedTarget();
				Write(target == null ? "lab> " : $"lab[{target}]> ");
				var read = Task.Run(async () => await input.ReadLineAsync(stop.Token));
				var completed = await Task.WhenAny(read, disconnected.Task);

				if (completed == disconnected.Task)
					return 1;

				var line = await read;
				var trimmed = line?.Trim();

				if (trimmed == null || trimmed is "q" or "quit" or "exit")
					return 0;

				if (trimmed.Length == 0)
					continue;

				if (!await EnsureConnectedAsync(stop.Token))
				{
					WriteLine("(not connected; command not sent)");
					continue;
				}

				var command = translate(line.Trim());

				if (command != null && !await SendAsync(command, stop.Token))
					WriteLine("(not connected; command not sent)");
			}
		}
		finally
		{
			stop.Cancel();
			client?.Dispose();

			try
			{
				await retry;
			}
			catch (OperationCanceledException) when (stop.IsCancellationRequested)
			{
			}
		}
	}

	private async Task RetryAsync(CancellationToken cancellation)
	{
		while (!cancellation.IsCancellationRequested)
		{
			if (!await EnsureConnectedAsync(cancellation) && exitOnDisconnect)
			{
				disconnected.TrySetResult();
				return;
			}

			await Task.Delay(retryInterval, cancellation);
		}
	}

	private async Task<bool> EnsureConnectedAsync(CancellationToken cancellation)
	{
		await gate.WaitAsync(cancellation);

		try
		{
			if (client != null)
				return true;

			TcpClient candidate = null;

			try
			{
				using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
				timeout.CancelAfter(connectionTimeout);
				candidate = await Program.ConnectAsync(host, port, timeout.Token);
				var stream = candidate.GetStream();
				var reader = new StreamReader(stream);
				var newWriter = new StreamWriter(stream) { AutoFlush = true };
				string greeting;

				do
				{
					greeting = await reader.ReadLineAsync(timeout.Token) ?? throw new IOException("The lab closed the connection before its greeting.");

					if (onLine(greeting))
						WriteLine(greeting);
				}
				while (!greeting.StartsWith("* lab ready", StringComparison.Ordinal));

				var target = selectedTarget();

				if (connectedBefore && target != null)
					await newWriter.WriteLineAsync("select " + Channel.Quote(target));

				client = candidate;
				writer = newWriter;
				WriteLine(connectedBefore ? "(reconnected: new session; previous leases are gone)" : "(connected)");
				connectedBefore = true;
				outageReported = false;
				_ = PumpAsync(candidate, reader, cancellation);
				return true;
			}
			catch (Exception exception) when (exception is SocketException or IOException or OperationCanceledException)
			{
				candidate?.Dispose();

				if (cancellation.IsCancellationRequested)
					throw;

				if (!outageReported)
				{
					WriteLine($"(not connected to {host}:{port}: {exception.Message})");
					outageReported = true;
				}

				return false;
			}
		}
		finally
		{
			gate.Release();
		}
	}

	private async Task<bool> SendAsync(string command, CancellationToken cancellation)
	{
		await gate.WaitAsync(cancellation);

		try
		{
			if (client == null)
				return false;

			try
			{
				await writer.WriteLineAsync(command);
				return true;
			}
			catch (Exception exception) when (exception is IOException or ObjectDisposedException)
			{
				DropConnection();
				return false;
			}
		}
		finally
		{
			gate.Release();
		}
	}

	private async Task PumpAsync(TcpClient connection, StreamReader reader, CancellationToken cancellation)
	{
		try
		{
			while (await reader.ReadLineAsync(cancellation) is { } line)
			{
				if (onLine(line))
					WriteLine(line);
			}
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
		{
			if (!cancellation.IsCancellationRequested && exception is not IOException and not ObjectDisposedException)
				throw;
		}
		finally
		{
			await gate.WaitAsync();

			try
			{
				if (client == connection)
					DropConnection();
			}
			finally
			{
				gate.Release();
			}
		}
	}

	private void DropConnection()
	{
		client?.Dispose();
		client = null;
		writer = null;

		if (!stop.IsCancellationRequested && !outageReported)
		{
			WriteLine("(connection dropped; session and leases lost)");
			outageReported = true;
		}

		if (exitOnDisconnect)
			disconnected.TrySetResult();
	}

	private void Write(string text)
	{
		lock (outputLock)
		{
			output.Write(text);
			output.Flush();
		}
	}

	private void WriteLine(string text)
	{
		lock (outputLock)
		{
			output.WriteLine(text);
			output.Flush();
		}
	}

	public void Dispose()
	{
		stop.Cancel();
		client?.Dispose();
	}
}
