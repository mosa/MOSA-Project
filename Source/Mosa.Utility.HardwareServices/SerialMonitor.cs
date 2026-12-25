// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Globalization;
using System.IO.Ports;
using System.Text;

namespace Mosa.Utility.HardwareServices;

public static class SerialMonitor
{
	private const int MaximumLineLength = 4096;
	private const int StatusIntervalMilliseconds = 1000;
	private static readonly TimeSpan PowerSilenceThreshold = TimeSpan.FromSeconds(30);

	public static async Task RunAsync(string portName, Action<string> output, CancellationToken token, Func<char> readCommand = null, Func<CancellationToken, Task> powerCycle = null, Func<TimeSpan> networkIdle = null, Func<CancellationToken, Task> powerOn = null)
	{
		ArgumentNullException.ThrowIfNull(output);
		using var serial = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One) { Handshake = Handshake.None, WriteTimeout = 1000 };
		serial.Open();

		var stopwatch = Stopwatch.StartNew();
		var buffer = new byte[4096];
		var lineBuffer = new StringBuilder();
		var nextStatus = TimeSpan.Zero;
		var previousStatus = string.Empty;
		var rebootSent = (TimeSpan?)null;
		var previousCountdown = (int?)null;
		var pciDeviceCount = 0;
		var memoryMapEntries = 0;
		var expectedMemoryMapEntries = (int?)null;
		var availableMemory = (ulong?)null;
		var hasPassMarker = false;
		var hasFailMarker = false;
		var hasReceivedData = false;
		var inMemoryMap = false;
		var lineTruncated = false;
		var powerQuietReported = false;
		var lastReceived = (TimeSpan?)null;

		output($"[SERIAL] MOSA Serial Monitor | {portName} | 115200 baud, 8N1, no flow control");
		output(readCommand == null ? "[SERIAL] Press Ctrl+C to stop." : powerCycle == null ? "[SERIAL] Press R to reboot; Ctrl+C to stop." : "[SERIAL] Press R to reboot; P to power cycle; Ctrl+C to stop.");

		if (powerOn != null && serial.BytesToRead == 0)
		{
			output("[POWER] No serial data at startup; requesting power on once.");
			await powerOn(token);
		}

		while (!token.IsCancellationRequested)
		{
			var command = readCommand?.Invoke();
			if (command == 'p')
			{
				if (powerCycle == null)
					output("[POWER] Power cycling is available in remote-debug only.");
				else
				{
					rebootSent = null;
					previousCountdown = null;
					output("[POWER] Manual power cycle requested.");
					await powerCycle(token);
				}
			}
			else if (command == 'r')
			{
				if (rebootSent.HasValue)
				{
					output("[REBOOT] Already waiting for the target to restart.");
				}
				else
				{
					serial.Write("\nMOSA.REBOOT\n");
					rebootSent = stopwatch.Elapsed;
					previousCountdown = null;
					output("[REBOOT] Request sent; recovery after 30 seconds without serial, PXE, or TFTP activity.");
				}
			}

			var available = serial.BytesToRead;
			if (available > 0)
			{
				var count = serial.Read(buffer, 0, Math.Min(buffer.Length, available));
				lastReceived = stopwatch.Elapsed;
				if (!hasReceivedData)
				{
					hasReceivedData = true;
					output($"[SERIAL] First data received: {count} bytes at {FormatElapsed(stopwatch.Elapsed)}.");
					output("[POWER] Target-on evidence: serial activity observed; no power sensor is configured.");
				}
				else if (powerQuietReported)
				{
					output($"[POWER] Serial activity resumed at {FormatElapsed(stopwatch.Elapsed)}.");
				}
				powerQuietReported = false;

				for (var i = 0; i < count; i++)
				{
					var value = buffer[i];
					if (value == '\n')
					{
						var line = lineBuffer.ToString();
						if (lineTruncated)
							line += "... [line truncated]";

						if (rebootSent.HasValue && IsStartupObserved(line))
						{
							rebootSent = null;
							pciDeviceCount = 0;
							memoryMapEntries = 0;
							inMemoryMap = false;
							expectedMemoryMapEntries = null;
							availableMemory = null;
							hasPassMarker = false;
							hasFailMarker = false;
							output("[REBOOT] Target startup observed.");
						}

						if (line.StartsWith("PCI:", StringComparison.Ordinal))
							pciDeviceCount++;

						if (line.Contains("Available Memory:", StringComparison.Ordinal))
						{
							var separator = line.LastIndexOf(':');

							if (ulong.TryParse(line.AsSpan(separator + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes))
								availableMemory = bytes;
						}

						if (line.StartsWith("BootMemoryMap - Dump:", StringComparison.Ordinal))
						{
							inMemoryMap = true;
							memoryMapEntries = 0;
							expectedMemoryMapEntries = null;
						}
						else if (inMemoryMap && line.StartsWith("Entries:", StringComparison.Ordinal))
						{
							if (int.TryParse(line.AsSpan("Entries:".Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var entries))
								expectedMemoryMapEntries = entries;
						}
						else if (inMemoryMap && line.StartsWith("Start:", StringComparison.Ordinal))
						{
							memoryMapEntries++;
						}
						else if (inMemoryMap && line.Length == 0)
						{
							inMemoryMap = false;
						}

						hasPassMarker |= line.Contains("##PASS##", StringComparison.OrdinalIgnoreCase) || line.Contains("BENCHMARKS,PASS", StringComparison.OrdinalIgnoreCase);
						hasFailMarker |= line.Contains("##FAIL##", StringComparison.OrdinalIgnoreCase) || line.Contains("BENCHMARKS,FAIL", StringComparison.OrdinalIgnoreCase);
						output("[SERIAL] " + line);
						lineBuffer.Clear();
						lineTruncated = false;
					}
					else if (value != '\r')
					{
						if (lineBuffer.Length < MaximumLineLength)
						{
							if (value is >= 0x20 and <= 0x7E || value == '\t')
								lineBuffer.Append((char)value);
							else
								lineBuffer.Append("\\x").Append(value.ToString("X2"));
						}
						else
						{
							lineTruncated = true;
						}
					}
				}
			}

			var elapsed = stopwatch.Elapsed;
			var serialIdle = lastReceived.HasValue ? elapsed - lastReceived.Value : TimeSpan.MaxValue;
			var networkIdleTime = networkIdle?.Invoke() ?? TimeSpan.MaxValue;
			if (IsRebootTimedOut(rebootSent, elapsed, serialIdle, networkIdleTime))
			{
				rebootSent = null;
				previousCountdown = null;
				if (powerCycle == null)
					output("[REBOOT] No activity for 30 seconds; power-cycle manually.");
				else
				{
					output("[REBOOT] No activity for 30 seconds; requesting one power cycle.");
					await powerCycle(token);
				}
			}
			else
			{
				var countdown = GetRebootCountdown(rebootSent, elapsed, serialIdle, networkIdleTime);
				if (countdown.HasValue && countdown != previousCountdown)
					output($"[REBOOT] No activity; recovery in {countdown.Value} seconds.");

				previousCountdown = countdown;
			}

			if (hasReceivedData && !powerQuietReported && elapsed - lastReceived.Value >= PowerSilenceThreshold)
			{
				output("[POWER] Serial has been quiet for 30 seconds; power-off cannot be confirmed without a power sensor.");
				powerQuietReported = true;
			}

			if (elapsed >= nextStatus)
			{
				var status = GetStatus(portName, elapsed, pciDeviceCount, memoryMapEntries, expectedMemoryMapEntries, availableMemory, hasPassMarker, hasFailMarker, lastReceived);
				if (status != previousStatus)
				{
					output(status);
					previousStatus = status;
				}

				nextStatus = elapsed + TimeSpan.FromMilliseconds(StatusIntervalMilliseconds);
			}

			await Task.Delay(50, token);
		}
	}

	internal static bool IsStartupObserved(string line)
	{
		return line is "[Serial Debug]" or "Program::EntryPoint()" or "Nova Windows desktop started." or "Desktop first frame presented." or "##PASS##";
	}

	internal static bool IsRebootTimedOut(TimeSpan? sent, TimeSpan elapsed, TimeSpan? serialIdle = null, TimeSpan? networkIdle = null)
	{
		return GetRebootIdle(sent, elapsed, serialIdle, networkIdle) >= TimeSpan.FromSeconds(30);
	}

	internal static int? GetRebootCountdown(TimeSpan? sent, TimeSpan elapsed, TimeSpan? serialIdle = null, TimeSpan? networkIdle = null)
	{
		var idle = GetRebootIdle(sent, elapsed, serialIdle, networkIdle);
		if (!idle.HasValue || idle.Value < TimeSpan.FromSeconds(10) || idle.Value >= TimeSpan.FromSeconds(30))
			return null;

		return 30 - (int)(idle.Value.TotalSeconds / 5) * 5;
	}

	private static TimeSpan? GetRebootIdle(TimeSpan? sent, TimeSpan elapsed, TimeSpan? serialIdle, TimeSpan? networkIdle)
	{
		if (!sent.HasValue)
			return null;

		var idle = elapsed - sent.Value;
		if (serialIdle.HasValue && serialIdle.Value < idle)
			idle = serialIdle.Value;

		if (networkIdle.HasValue && networkIdle.Value < idle)
			idle = networkIdle.Value;

		return idle;
	}

	internal static string GetStatus(string portName, TimeSpan uptime, int pciDeviceCount, int memoryMapEntries, int? expectedMemoryMapEntries, ulong? availableMemory, bool hasPassMarker, bool hasFailMarker, TimeSpan? lastReceived)
	{
		var state = hasFailMarker ? "FAIL" : hasPassMarker ? "PASS" : lastReceived == null ? "waiting for serial data" : uptime - lastReceived.Value > TimeSpan.FromSeconds(5) ? "idle" : "receiving";
		var status = $"[STATUS] {portName}: {state}";
		if (availableMemory.HasValue)
			status += $" | {availableMemory.Value / (1024d * 1024 * 1024):F2} GiB available";

		if (memoryMapEntries > 0)
			status += expectedMemoryMapEntries.HasValue ? $" | map {memoryMapEntries}/{expectedMemoryMapEntries.Value}" : $" | map {memoryMapEntries}";

		if (pciDeviceCount > 0)
			status += $" | PCI {pciDeviceCount}";

		return status;
	}

	private static string FormatElapsed(TimeSpan elapsed)
	{
		return $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
	}
}
