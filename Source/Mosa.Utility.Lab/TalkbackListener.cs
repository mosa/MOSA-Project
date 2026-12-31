// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Mosa.Utility.Lab;

// The connect-back listener (spec 14.3). A booted OS proves
// which run it belongs to by presenting the run's token as the
// first datum on its connection; the lab then binds that
// stream to the run. Two transports, one registry:
//
//   TCP - the guest connects to the lab's command port and its
//         first LINE is the token (Session claims it and turns
//         the connection into a conduit; see Session.RunAsync).
//   UDP - the lab listens on the command port number over UDP;
//         the first datagram from an endpoint is its token.
//
// An unknown or stale token is an unowned event: logged, never
// bound (spec 14.3). For a device whose serial is udp, the
// bound stream is the device's serial; for any device it may
// carry guest messages, which land in the lab log and as a
// talkback event for the run's owner and followers.
internal sealed class TalkbackListener : IDisposable
{
	private readonly LabHost host;
	private readonly UdpClient udp;
	private readonly CancellationTokenSource stop = new CancellationTokenSource();
	private readonly Dictionary<string, Run> byToken = new Dictionary<string, Run>(StringComparer.Ordinal);
	private readonly Dictionary<string, IPEndPoint> udpEndpoints = new Dictionary<string, IPEndPoint>(StringComparer.Ordinal);
	private readonly Dictionary<string, Action<byte[]>> tcpWriters = new Dictionary<string, Action<byte[]>>(StringComparer.Ordinal);
	private readonly object sync = new object();

	public TalkbackListener(LabHost host)
	{
		this.host = host;
		udp = new UdpClient(new IPEndPoint(IPAddress.Any, host.BoundPort));
		_ = UdpLoop();
	}

	public void Register(Run run)
	{
		lock (sync)
			byToken[run.Token] = run;
	}

	public void Unregister(Run run)
	{
		lock (sync)
		{
			byToken.Remove(run.Token);
			udpEndpoints.Remove(run.Token);
			tcpWriters.Remove(run.Token);
		}

		(run.Device.SerialSource as UdpSerialSource)?.Bind(null);
	}

	public static bool IsTokenShape(string text)
	{
		if (text == null || text.Length != 11 || text[3] != '-' || text[7] != '-')
			return false;

		foreach (var c in text)
		{
			if (c != '-' && !(c is >= '0' and <= '9' or >= 'A' and <= 'Z'))
				return false;
		}

		return true;
	}

	// A TCP connection whose first line is a live run's token
	// becomes that run's conduit. The writer is how lab-side
	// sends (the send command, through the udp source) reach
	// the guest.
	public bool TryClaimTcp(string token, Action<byte[]> writer, out Run run)
	{
		lock (sync)
		{
			if (!byToken.TryGetValue(token, out run))
				return false;

			tcpWriters[token] = writer;
		}

		Bind(run, "tcp");
		return true;
	}

	public void ReleaseTcp(Run run)
	{
		lock (sync)
			tcpWriters.Remove(run.Token);

		(run.Device.SerialSource as UdpSerialSource)?.Bind(null);
	}

	public void FeedTcp(Run run, byte[] chunk) => Route(run, chunk);

	public bool IsBound(Run run)
	{
		lock (sync)
			return tcpWriters.ContainsKey(run.Token) || udpEndpoints.ContainsKey(run.Token);
	}

	public bool Send(Run run, byte[] data)
	{
		Action<byte[]> writer;
		IPEndPoint endpoint;

		lock (sync)
		{
			tcpWriters.TryGetValue(run.Token, out writer);
			udpEndpoints.TryGetValue(run.Token, out endpoint);
		}

		if (writer != null)
		{
			writer(data);
			return true;
		}

		if (endpoint != null)
		{
			try
			{
				udp.Send(data, data.Length, endpoint);
				return true;
			}
			catch (SocketException)
			{
				return false;
			}
		}

		return false;
	}

	private void Bind(Run run, string transport)
	{
		host.Log.Write("talkback", $"device {run.Device.Name} run {run.Id}: guest bound via {transport}.");
		host.SendRunEvent(run, $"talkback-bound transport={transport}");
		(run.Device.SerialSource as UdpSerialSource)?.Bind(run);
	}

	private void Route(Run run, byte[] chunk)
	{
		if (run.ShutdownRequested)
		{
			lock (run)
			{
				var text = run.ShutdownReply + Encoding.ASCII.GetString(chunk);
				var lines = text.Split('\n');

				foreach (var line in lines[..^1])
				{
					var reply = line.Trim();

					if (reply is "shutdown-ack" or "shutdown accepted" or "ack shutdown"
						|| reply.Contains("shutdown.accepted", StringComparison.Ordinal))
						run.GuestShutdownAcknowledged = true;
				}

				run.ShutdownReply = lines[^1].Length <= 256 ? lines[^1] : lines[^1][^256..];
			}
		}

		if (run.Device.SerialSource is UdpSerialSource udpSource)
		{
			udpSource.Feed(chunk);
			return;
		}

		host.Log.Write("talkback", $"device {run.Device.Name} run {run.Id}: {chunk.Length} byte(s) from the guest.");
		host.SendRunEvent(run, $"talkback bytes={chunk.Length}");
	}

	private async Task UdpLoop()
	{
		while (!stop.IsCancellationRequested)
		{
			UdpReceiveResult received;

			try
			{
				received = await udp.ReceiveAsync(stop.Token);
			}
			catch (Exception)
			{
				return;
			}

			Run bound = null;

			lock (sync)
			{
				foreach (var pair in udpEndpoints)
				{
					if (pair.Value.Equals(received.RemoteEndPoint) && byToken.TryGetValue(pair.Key, out var run))
						bound = run;
				}
			}

			if (bound != null)
			{
				Route(bound, received.Buffer);
				continue;
			}

			// Unbound endpoint: the datagram must be a token.
			var text = Encoding.ASCII.GetString(received.Buffer).Trim();

			if (IsTokenShape(text))
			{
				Run run;

				lock (sync)
				{
					if (byToken.TryGetValue(text, out run))
						udpEndpoints[text] = received.RemoteEndPoint;
				}

				if (run != null)
				{
					Bind(run, "udp");
					continue;
				}
			}

			host.Log.Write("talkback", $"unowned UDP datagram from {received.RemoteEndPoint} ({received.Buffer.Length} bytes) - no live token matched.");
		}
	}

	public void Dispose()
	{
		stop.Cancel();
		udp.Dispose();
		stop.Dispose();
	}
}
