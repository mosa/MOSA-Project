// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Mosa.TestSupport;

/// <summary>Shared loopback-test deadlines, server readiness, diagnostics, and shutdown.</summary>
internal sealed class SocketTestSession : IAsyncDisposable
{
	private readonly CancellationTokenSource deadline;
	private readonly ConcurrentQueue<string> messages = new();
	private readonly Action<string> output;
	private Task server;

	public IPEndPoint EndPoint { get; private set; }

	public SocketTestSession(Action<string> output = null, TimeSpan? timeout = null, CancellationToken cancellation = default)
	{
		this.output = output;
		deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
		deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(10));
	}

	public void Log(string message)
	{
		messages.Enqueue(message);
		output?.Invoke(message);
	}

	public async Task StartAsync(Func<Action<IPEndPoint>, Action<string>, CancellationToken, Task> start)
	{
		if (server != null)
			throw new InvalidOperationException("A server has already been started for this session.");

		var ready = new TaskCompletionSource<IPEndPoint>(TaskCreationOptions.RunContinuationsAsynchronously);
		server = start(endpoint => ready.TrySetResult(endpoint), Log, deadline.Token);
		EndPoint = await RunAsync("server readiness", async token =>
		{
			var completed = await Task.WhenAny(ready.Task, server).WaitAsync(token);

			if (completed == server)
			{
				await server;
				throw new IOException("Server stopped before reporting readiness.");
			}

			return await ready.Task;
		});
		Log($"[Test] Server ready at {EndPoint}.");
	}

	/// <summary>The action must pass the supplied token to its asynchronous I/O or event wait.</summary>
	public async Task<T> RunAsync<T>(string operation, Func<CancellationToken, Task<T>> action)
	{
		Log($"[Test] {operation}.");
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);

		try
		{
			cancellation.Token.ThrowIfCancellationRequested();
			var pending = action(cancellation.Token);

			try
			{
				if (server != null)
				{
					await Task.WhenAny(pending, server).WaitAsync(cancellation.Token);

					if (!pending.IsCompleted)
					{
						await server;
						throw new IOException($"Server stopped during {operation}.{Environment.NewLine}{string.Join(Environment.NewLine, messages)}");
					}
				}

				return await pending;
			}
			finally
			{
				cancellation.Cancel();

				// A failed server must not leave a competing socket receive or accept alive.
				try
				{
					await pending;
				}
				catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
				{
				}
			}
		}
		catch (OperationCanceledException ex) when (deadline.IsCancellationRequested)
		{
			throw new TimeoutException($"Socket test deadline expired during {operation}.{Environment.NewLine}{string.Join(Environment.NewLine, messages)}", server?.Exception ?? (Exception)ex);
		}
	}

	public Task RunAsync(string operation, Func<CancellationToken, Task> action)
		=> RunAsync(operation, async token =>
		{
			await action(token);
			return true;
		});

	public Task<UdpReceiveResult> ReceiveAsync(UdpClient client)
		=> RunAsync($"UDP receive on {client.Client.LocalEndPoint}", token => client.ReceiveAsync(token).AsTask());

	public Task<TcpClient> AcceptAsync(TcpListener listener)
		=> RunAsync($"TCP accept on {listener.LocalEndpoint}", token => listener.AcceptTcpClientAsync(token).AsTask());

	public Task ConnectAsync(TcpClient client, IPEndPoint endpoint)
		=> RunAsync($"TCP connect to {endpoint}", token => client.ConnectAsync(endpoint.Address, endpoint.Port, token).AsTask());

	public Task<string> ReadLineAsync(StreamReader reader)
		=> RunAsync("TCP line receive", token => reader.ReadLineAsync(token).AsTask());

	public async ValueTask DisposeAsync()
	{
		try
		{
			deadline.Cancel();

			if (server != null)
			{
				try
				{
					await server.WaitAsync(TimeSpan.FromSeconds(15));
				}
				catch (TimeoutException ex)
				{
					throw new TimeoutException($"Socket test server did not stop.{Environment.NewLine}{string.Join(Environment.NewLine, messages)}", ex);
				}
			}
		}
		finally
		{
			deadline.Dispose();
		}
	}
}
