// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;

namespace Mosa.TestSupport;

/// <summary>One TFTP transfer, with bounded RRQ retransmission and an owned transfer endpoint.</summary>
internal sealed class TftpTestClient : IDisposable
{
	private readonly SocketTestSession session;
	private readonly UdpClient client = new(new IPEndPoint(IPAddress.Loopback, 0));
	private bool requested;

	public TftpTestClient(SocketTestSession session)
	{
		this.session = session;
	}

	public Task<UdpReceiveResult> RequestAsync(byte[] request)
	{
		if (requested)
			throw new InvalidOperationException("Use a new client for each TFTP transfer.");

		requested = true;

		return session.RunAsync($"TFTP first response from {session.EndPoint}", async token =>
		{
			for (var attempt = 1; ; attempt++)
			{
				token.ThrowIfCancellationRequested();
				session.Log($"[Test] TFTP request to {session.EndPoint}, attempt {attempt}.");
				await client.SendAsync(request, session.EndPoint, token);
				using var retry = CancellationTokenSource.CreateLinkedTokenSource(token);
				retry.CancelAfter(TimeSpan.FromSeconds(2));

				try
				{
					while (true)
					{
						var response = await client.ReceiveAsync(retry.Token);

						if (!response.RemoteEndPoint.Address.Equals(session.EndPoint.Address))
						{
							session.Log($"[Test] Ignoring TFTP response from {response.RemoteEndPoint}.");
							continue;
						}

						// RRQ retries can create additional server transfers; accept only the chosen TID.
						client.Connect(response.RemoteEndPoint);
						session.Log($"[Test] TFTP transfer endpoint {response.RemoteEndPoint}.");
						return response;
					}
				}
				catch (OperationCanceledException) when (retry.IsCancellationRequested && !token.IsCancellationRequested)
				{
					session.Log("[Test] No first response; retransmitting TFTP request.");
				}
			}
		});
	}

	public Task<UdpReceiveResult> ReceiveAsync() => session.ReceiveAsync(client);

	public Task SendAsync(byte[] packet)
		=> session.RunAsync("TFTP acknowledgement", async token => { await client.SendAsync(packet, token); });

	public void Dispose() => client.Dispose();
}
