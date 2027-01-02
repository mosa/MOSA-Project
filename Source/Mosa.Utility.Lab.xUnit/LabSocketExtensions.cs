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

	/// <summary>Bounds a blocking socket operation by the session deadline.</summary>
	public static Task<T> RunBlockingAsync<T>(this SocketTestSession session, string operation, Func<T> action)
		=> session.RunAsync(operation, token => Task.Run(action, token).WaitAsync(token));

	public static Task RunBlockingAsync(this SocketTestSession session, string operation, Action action)
		=> session.RunAsync(operation, token => Task.Run(action, token).WaitAsync(token));

	public static T Run<T>(this SocketTestSession session, string operation, Func<T> action)
		=> session.RunBlockingAsync(operation, action).GetAwaiter().GetResult();

	public static void Run(this SocketTestSession session, string operation, Action action)
		=> session.RunBlockingAsync(operation, action).GetAwaiter().GetResult();

	public static Task WriteLineAsync(this SocketTestSession session, StreamWriter writer, string line)
		=> session.RunAsync("TCP line send", token => writer.WriteLineAsync(line.AsMemory(), token));
}
