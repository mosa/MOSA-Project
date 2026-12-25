// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Ports;
using System.Net;
using System.Net.Sockets;

namespace Mosa.Utility.HardwareServices;

public static class SerialBridge
{
	public static async Task RunAsync(string portName, IPAddress address, int port, Action<string> output, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(output);
		using var serial = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One) { Handshake = Handshake.None };
		serial.Open();
		var listener = new TcpListener(address, port);
		listener.Start(1);
		try
		{
			output($"[SERIAL] {portName} at 115200 8N1; waiting for one TCP client on {address}:{port}.");
			using var client = await listener.AcceptTcpClientAsync(token);
			output("[SERIAL] Client connected; start the target now.");
			using var network = client.GetStream();
			using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
			using var registration = stop.Token.Register(() => { client.Dispose(); serial.Close(); });
			var fromSerial = serial.BaseStream.CopyToAsync(network, stop.Token);
			var toSerial = network.CopyToAsync(serial.BaseStream, stop.Token);
			var completed = await Task.WhenAny(fromSerial, toSerial);
			try
			{
				await completed;
				if (completed == fromSerial && !token.IsCancellationRequested)
					throw new IOException("Serial connection ended unexpectedly.");
			}
			finally
			{
				stop.Cancel();
				try
				{
					await (completed == fromSerial ? toSerial : fromSerial);
				}
				catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or IOException)
				{
					// Closing both streams is expected to interrupt the remaining copy.
				}
			}
			output("[SERIAL] Client disconnected.");
		}
		finally
		{
			listener.Stop();
		}
	}
}
