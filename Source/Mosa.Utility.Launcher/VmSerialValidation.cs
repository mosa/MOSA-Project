// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace Mosa.Utility.Launcher;

internal static class VmSerialValidation
{
	public static bool Run(Process process, string host, ushort port, int timeoutSeconds, SerialLogValidation validation, string logPath, Action<string> output)
	{
		var serial = new StringBuilder();
		var errors = new List<string>();
		var started = false;

		try
		{
			if (timeoutSeconds <= 0)
				throw new ArgumentOutOfRangeException(nameof(timeoutSeconds), "Validation timeout must be positive.");

			process.Start();
			started = true;
			using var client = Connect(host, port, process);
			if (client == null)
			{
				errors.Add("Serial connection timed out or the VM exited before connecting.");
			}
			else
			{
				Capture(process, client, timeoutSeconds, serial, errors);
			}
		}
		catch (IOException exception)
		{
			errors.Add($"Serial capture failed: {exception.Message}");
		}
		catch (SocketException exception)
		{
			errors.Add($"Serial capture failed: {exception.Message}");
		}
		finally
		{
			if (started)
			{
				try
				{
					if (!process.HasExited)
						process.Kill(true);
				}
				catch (InvalidOperationException) when (process.HasExited)
				{
				}

				process.WaitForExit();
			}
		}

		File.WriteAllText(logPath, serial.ToString());
		output($"Serial debug log: {logPath}");
		errors.AddRange(validation.Evaluate(File.ReadAllText(logPath)));
		var report = new StringBuilder();
		foreach (var error in errors)
		{
			output(error);
			report.AppendLine(error);
		}

		var result = errors.Count == 0 ? "Validation Result: PASSED" : "Validation Result: FAILED";
		output(result);
		report.AppendLine(result);
		var reportPath = logPath + ".validation.txt";
		File.WriteAllText(reportPath, report.ToString());
		output($"Validation report: {reportPath}");
		return errors.Count == 0;
	}

	private static TcpClient Connect(string host, ushort port, Process process)
	{
		var timer = Stopwatch.StartNew();

		while (timer.Elapsed < TimeSpan.FromSeconds(10) && !process.HasExited)
		{
			var client = new TcpClient();
			try
			{
				client.Connect(host, port);
				return client;
			}
			catch (SocketException)
			{
				client.Dispose();
				Thread.Sleep(100);
			}
		}

		return null;
	}

	private static void Capture(Process process, TcpClient client, int timeoutSeconds, StringBuilder serial, List<string> errors)
	{
		var socket = client.Client;
		var timer = Stopwatch.StartNew();
		var quiet = Stopwatch.StartNew();
		var buffer = new byte[4096];
		var chars = new char[Encoding.UTF8.GetMaxCharCount(buffer.Length)];
		var decoder = Encoding.UTF8.GetDecoder();
		var markerSeen = false;
		var completed = false;

		while (timer.Elapsed < TimeSpan.FromSeconds(timeoutSeconds))
		{
			if (socket.Poll(100000, SelectMode.SelectRead))
			{
				var count = socket.Receive(buffer);
				if (count == 0)
				{
					if (process.WaitForExit(1000))
					{
						completed = process.ExitCode == 0;
						if (!completed)
							errors.Add($"VM exited with code {process.ExitCode}.");
					}
					else
						errors.Add("Serial connection closed before the VM completed.");

					break;
				}

				serial.Append(chars, 0, decoder.GetChars(buffer, 0, count, chars, 0));
				quiet.Restart();
				var text = serial.ToString();
				markerSeen = text.Contains("##PASS##", StringComparison.Ordinal) || text.Contains("##KILL##", StringComparison.Ordinal);
			}

			if (markerSeen && quiet.Elapsed >= TimeSpan.FromMilliseconds(500))
			{
				completed = true;
				break;
			}
		}

		serial.Append(chars, 0, decoder.GetChars(Array.Empty<byte>(), 0, 0, chars, 0, true));
		if (!completed && errors.Count == 0)
			errors.Add("VM validation timed out before the run completed.");
	}
}
