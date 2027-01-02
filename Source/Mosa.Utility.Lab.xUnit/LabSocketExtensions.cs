// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using Mosa.TestSupport;

namespace Mosa.Utility.Lab.xUnit;

internal static class LabSocketExtensions
{
	public static async Task ConnectLabAsync(this SocketTestSession session, TcpClient client, int port)
	{
		var endpoint = new IPEndPoint(IPAddress.Loopback, port);

		await session.ConnectAsync(client, endpoint);
		session.Log($"[Test] Connected to {endpoint}.");
	}

	/// <summary>
	/// Runs a blocking socket call. At the deadline, abort is disposed to close the connection,
	/// and the call is observed to completion before the timeout is reported.
	/// </summary>
	public static Task<T> RunBlockingAsync<T>(this SocketTestSession session, string operation, IDisposable abort, Func<T> action)
		=> session.RunAsync(operation, async token =>
		{
			using var registration = token.Register(abort.Dispose);

			try
			{
				var result = await Task.Run(action, token);
				token.ThrowIfCancellationRequested();
				return result;
			}
			catch (Exception exception) when (token.IsCancellationRequested && exception is not OperationCanceledException)
			{
				throw new OperationCanceledException(operation, exception, token);
			}
		});

	public static Task RunBlockingAsync(this SocketTestSession session, string operation, IDisposable abort, Action action)
		=> session.RunBlockingAsync(operation, abort, () =>
		{
			action();
			return true;
		});

	public static T Run<T>(this SocketTestSession session, string operation, IDisposable abort, Func<T> action)
		=> session.RunBlockingAsync(operation, abort, action).GetAwaiter().GetResult();

	public static void Run(this SocketTestSession session, string operation, IDisposable abort, Action action)
		=> session.RunBlockingAsync(operation, abort, action).GetAwaiter().GetResult();

	public static Task WriteLineAsync(this SocketTestSession session, StreamWriter writer, string line)
		=> session.RunAsync("TCP line send", token => writer.WriteLineAsync(line.AsMemory(), token));
}
