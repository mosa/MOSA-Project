// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mosa.Utility.UnitTests;

internal sealed class QemuBootMonitor : IDisposable
{
	private readonly TcpListener listener = new(IPAddress.Loopback, 0);
	private readonly bool hasVgaConsole;
	private TcpClient client;

	public QemuBootMonitor() : this(true)
	{
	}

	public QemuBootMonitor(bool hasVgaConsole)
	{
		this.hasVgaConsole = hasVgaConsole;
		listener.Start();
	}

	public void Configure(ProcessStartInfo startInfo)
	{
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		startInfo.Arguments += $" -qmp tcp:127.0.0.1:{port}";
	}

	public void Report(OutputStatusDelegate output)
	{
		if (!listener.Pending())
		{
			output("ERROR: QEMU boot monitor did not connect.");
			return;
		}

		try
		{
			client = listener.AcceptTcpClient();
			client.ReceiveTimeout = 2000;
			client.SendTimeout = 2000;
			using var stream = client.GetStream();
			using var reader = new StreamReader(stream);
			using var writer = new StreamWriter(stream) { AutoFlush = true };
			using var greeting = ReadMessage(reader);
			if (!greeting.RootElement.TryGetProperty("QMP", out _))
				throw new IOException("QEMU monitor did not send a QMP greeting.");

			Execute(reader, writer, "qmp_capabilities");
			output($"QEMU status: {Execute(reader, writer, "query-status")}");
			output("QEMU registers:");
			var registers = Execute(reader, writer, "human-monitor-command", new Dictionary<string, string> { ["command-line"] = "info registers" });
			foreach (var line in registers.Split('\n', StringSplitOptions.RemoveEmptyEntries))
				output($"  {line.TrimEnd()}");

			if (!hasVgaConsole)
				return;

			var memory = Execute(reader, writer, "human-monitor-command", new Dictionary<string, string> { ["command-line"] = "xp /2000xh 0xb8000" });
			output("QEMU VGA console:");
			var console = DecodeVgaConsole(memory).ToArray();
			if (console.Length == 0)
				output($"  No printable VGA text. First monitor memory line: {memory.Split('\n')[0].Trim()}");
			foreach (var line in console)
				output($"  {line}");
		}
		catch (IOException ex)
		{
			output($"ERROR: Unable to read QEMU boot diagnostics: {ex.Message}");
		}
		catch (SocketException ex)
		{
			output($"ERROR: Unable to connect to QEMU boot monitor: {ex.Message}");
		}
		catch (JsonException ex)
		{
			output($"ERROR: Invalid QEMU boot monitor response: {ex.Message}");
		}
	}

	private static JsonDocument ReadMessage(StreamReader reader)
	{
		var line = reader.ReadLine();
		if (line == null)
			throw new IOException("QEMU boot monitor closed the connection.");
		return JsonDocument.Parse(line);
	}

	private static string Execute(StreamReader reader, StreamWriter writer, string command, Dictionary<string, string> arguments = null)
	{
		writer.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object>
		{
			["execute"] = command,
			["arguments"] = arguments ?? new Dictionary<string, string>()
		}));
		while (true)
		{
			using var message = ReadMessage(reader);
			if (message.RootElement.TryGetProperty("error", out var error))
				throw new IOException($"QEMU monitor command '{command}' failed: {error}");
			if (message.RootElement.TryGetProperty("return", out var result))
				return result.ValueKind == JsonValueKind.String ? result.GetString() : result.GetRawText();
		}
	}

	internal static IEnumerable<string> DecodeVgaConsole(string memory)
	{
		var characters = new List<char>(2000);
		foreach (var line in memory.Split('\n'))
		{
			var colon = line.IndexOf(':');
			if (colon < 0)
				continue;
			foreach (Match match in Regex.Matches(line[(colon + 1)..], @"0x([0-9a-fA-F]{4})\b"))
			{
				var value = Convert.ToUInt16(match.Groups[1].Value, 16) & 0xFF;
				characters.Add(value is >= 32 and <= 126 ? (char)value : ' ');
			}
		}
		for (var offset = 0; offset < characters.Count; offset += 80)
		{
			var line = new string(characters.Skip(offset).Take(80).ToArray()).TrimEnd();
			if (line.Length != 0)
				yield return line;
		}
	}

	public void Dispose()
	{
		client?.Dispose();
		listener.Dispose();
	}
}
