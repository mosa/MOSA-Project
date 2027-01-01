// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Ports;
using System.Net.Sockets;

namespace Mosa.Utility.Lab;

// A physical device's serial channel (spec 12.1). One source
// per device, owned by the host, started on first need and kept
// for the lab's lifetime: MOSA serial is 115200 8N1 on COM1, and
// the transports differ - a local port, a serial-over-TCP
// server, or the guest's own connect-back stream (udp).
internal interface ISerialSource : IDisposable
{
	event Action<byte[]> Received;

	bool Connected { get; }

	void Start();

	void Write(byte[] data);
}

// A local serial port: rs232 or ttl in device.txt terms - the
// wire does not care which electrical standard the adapter
// speaks.
internal sealed class PortSerialSource : ISerialSource
{
	private readonly SerialPort port;
	private readonly CancellationTokenSource stop = new CancellationTokenSource();

	public PortSerialSource(string portName)
	{
		port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One);
	}

	public event Action<byte[]> Received;

	public bool Connected => port.IsOpen;

	public void Start()
	{
		port.Open();
		_ = Pump();
	}

	private async Task Pump()
	{
		var buffer = new byte[4096];

		try
		{
			while (!stop.IsCancellationRequested)
			{
				var read = await port.BaseStream.ReadAsync(buffer, 0, buffer.Length, stop.Token);

				if (read == 0)
					return;

				Received?.Invoke(buffer.AsSpan(0, read).ToArray());
			}
		}
		catch (Exception)
		{
			// Port unplugged or closed: the source goes quiet;
			// a run relying on it ends by its own timeout.
		}
	}

	public void Write(byte[] data)
	{
		if (!port.IsOpen)
			throw new LabException("no-serial", "The serial port is not open.");

		port.BaseStream.Write(data, 0, data.Length);
	}

	public void Dispose()
	{
		stop.Cancel();
		port.Dispose();
		stop.Dispose();
	}
}

// A serial-over-TCP server (a device server on the bench LAN):
// the lab connects out, the guest's bytes arrive as stream data.
internal sealed class TcpSerialSource : ISerialSource
{
	private readonly string hostName;
	private readonly int portNumber;
	private readonly TcpClient client = new TcpClient();
	private readonly CancellationTokenSource stop = new CancellationTokenSource();

	private NetworkStream stream;

	public TcpSerialSource(string hostName, int portNumber)
	{
		this.hostName = hostName;
		this.portNumber = portNumber;
	}

	public event Action<byte[]> Received;

	public bool Connected => stream != null && client.Connected;

	public void Start()
	{
		client.Connect(hostName, portNumber);
		stream = client.GetStream();
		_ = Pump();
	}

	private async Task Pump()
	{
		var buffer = new byte[4096];

		try
		{
			while (!stop.IsCancellationRequested)
			{
				var read = await stream.ReadAsync(buffer, 0, buffer.Length, stop.Token);

				if (read == 0)
					return;

				Received?.Invoke(buffer.AsSpan(0, read).ToArray());
			}
		}
		catch (Exception)
		{
			// Server went away; same rule as an unplugged port.
		}
	}

	public void Write(byte[] data)
	{
		if (!Connected)
			throw new LabException("no-serial", "The serial TCP connection is not open.");

		stream.Write(data, 0, data.Length);
	}

	public void Dispose()
	{
		stop.Cancel();
		stream?.Dispose();
		client.Dispose();
		stop.Dispose();
	}
}

// The UDP pseudo-serial (spec 12.1/14.3): the device has no
// serial port, so the booted OS connects back to the lab and
// that stream IS its serial. The TalkbackListener feeds this
// source when a guest binds with the run's token; writes queue
// until a guest is bound (protocol 5.10), then go out through
// the listener on whichever transport the guest used.
internal sealed class UdpSerialSource : ISerialSource
{
	private readonly LabHost host;
	private readonly Device device;
	private readonly Queue<byte[]> queued = new Queue<byte[]>();
	private readonly object queueLock = new object();

	private Run boundRun;

	public UdpSerialSource(LabHost host, Device device)
	{
		this.host = host;
		this.device = device;
	}

	public event Action<byte[]> Received;

	public bool Connected => boundRun != null;

	public void Start()
	{
	}

	// Called by the TalkbackListener when a guest binds (or
	// leaves). A fresh bind flushes what was queued for it.
	public void Bind(Run run)
	{
		boundRun = run;

		if (run == null)
			return;

		lock (queueLock)
		{
			while (queued.Count > 0)
				host.Talkback.Send(run, queued.Dequeue());
		}
	}

	public void Feed(byte[] data) => Received?.Invoke(data);

	public void Write(byte[] data)
	{
		if (boundRun != null && host.Talkback.Send(boundRun, data))
			return;

		lock (queueLock)
			queued.Enqueue(data);
	}

	public void Dispose()
	{
	}
}
