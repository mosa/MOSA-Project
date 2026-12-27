// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Text.RegularExpressions;

namespace Mosa.Utility.HardwareDebugger;

public static class SerialMonitor
{
	private const int MaximumLineLength = 4096;
	private const int StatusIntervalMilliseconds = 1000;
	private static readonly TimeSpan PowerSilenceThreshold = TimeSpan.FromSeconds(30);
	private static readonly Regex ConsoleColorPattern = new(@"\\x1B\[[0-9;]*m", RegexOptions.CultureInvariant);
	internal static string StripConsoleColors(string line) => ConsoleColorPattern.Replace(line, string.Empty);

	private static readonly Regex M1RecordPattern = new(
		"""\AM1 (?<severity>[EWIDT]) (?<component>[a-z][a-z0-9_.-]*) (?<event>[a-z][a-z0-9_.-]*)(?: (?<key>[a-z][a-z0-9_.]*)=(?<value>[A-Za-z0-9_./-]+|"(?:[\x20-\x21\x23-\x5B\x5D-\x7E]|\\(?:[\\"rn]|x[0-9A-F]{2}))*"))*\z""",
		RegexOptions.CultureInvariant);

	public static async Task RunAsync(string portName, Action<string> output, CancellationToken token, Func<char> readCommand = null, Func<CancellationToken, Task> powerCycle = null, Func<TimeSpan> networkIdle = null, Func<CancellationToken, Task> powerOn = null, Func<CancellationToken, Task> wake = null, Func<CancellationToken, Task> probe = null, Func<CancellationToken, Task> manualPowerOn = null, Func<CancellationToken, Task> powerOff = null, bool stopOnStartup = false, Func<bool> startupCompletionEnabled = null)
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
		var rebootAcknowledged = false;
		var previousCountdown = (int?)null;
		var pciDeviceCount = 0;
		var memory = new MemoryInventory();
		var hasPassMarker = false;
		var hasFailMarker = false;
		var hasReceivedData = false;
		var lineTruncated = false;
		var powerQuietReported = false;
		var lastReceived = (TimeSpan?)null;
		var lastDebugActivity = (TimeSpan?)null;
		var shutdownSent = (TimeSpan?)null;

		output($"[SERIAL] MOSA Serial Monitor | {portName} | 115200 baud, 8N1, no flow control");
		WriteCommandHelp(output, readCommand != null, powerCycle != null, wake != null, probe != null, manualPowerOn != null, powerOff != null);

		if (powerOn != null && serial.BytesToRead == 0)
		{
			output("[POWER] No serial data at startup; requesting power on once.");
			await powerOn(token);
		}

		while (!token.IsCancellationRequested)
		{
			var command = readCommand?.Invoke();
			if (CancelsRecovery(command))
			{
				lastDebugActivity = null;
				rebootSent = null;
				rebootAcknowledged = false;
				previousCountdown = null;
				shutdownSent = null;
			}

			if (lastDebugActivity.HasValue && command is 'r' or 'p')
				lastDebugActivity = stopwatch.Elapsed;
			if (command == '?')
			{
				WriteCommandHelp(output, true, powerCycle != null, wake != null, probe != null, manualPowerOn != null, powerOff != null);
			}
			else if (command == 'i')
			{
				lastDebugActivity = stopwatch.Elapsed;
				output("[POWER] Debug activity recorded; guest idle shutdown in 10 minutes. Press C to cancel.");
			}
			else if (command == 'c')
			{
				output("[POWER] Idle shutdown and restart recovery cancelled.");
			}
			else if (command == 's')
			{
				serial.Write("\nMOSA.SHUTDOWN\n");
				shutdownSent = stopwatch.Elapsed;
				output("[POWER] Guest shutdown requested; external power stays on and restart recovery is disabled.");
			}
			else if (command is 'n' or 'o')
			{
				await ExecuteManualPowerAsync(command == 'n', command == 'n' ? manualPowerOn : powerOff, output, token);
			}
			else if (command == 'a')
			{
				if (probe == null)
					output("[ARP] Target probing is available in remote-debug only.");
				else
					await probe(token);
			}
			else if (command == 'w')
			{
				if (wake == null)
					output("[WAKE] Wake-on-LAN is available in remote-debug only.");
				else
					await wake(token);
			}
			else if (command == 'p')
			{
				if (powerCycle == null)
					output("[POWER] Power cycling is available in remote-debug only.");
				else
				{
					rebootSent = null;
					rebootAcknowledged = false;
					previousCountdown = null;
					output("[POWER] Power cycle requested.");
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
					rebootAcknowledged = false;
					previousCountdown = null;
					output("[REBOOT] Request sent; waiting up to 2 seconds for acknowledgement.");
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
					output($"[SERIAL] First data received: {count} bytes at {FormatElapsed(stopwatch.Elapsed)}. {FormatFirstDataPreview(buffer.AsSpan(0, count))}");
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
						var line = StripConsoleColors(lineBuffer.ToString());
						if (lineTruncated)
							line += "... [line truncated]";

						if (!lineTruncated && shutdownSent.HasValue && IsShutdownAcknowledged(line))
						{
							shutdownSent = null;
							output("[POWER] Guest accepted shutdown; actual soft-off and Wake-on-LAN readiness are unconfirmed.");
						}

						if (!lineTruncated && rebootSent.HasValue && !rebootAcknowledged && IsRebootAcknowledged(line))
						{
							rebootAcknowledged = true;
							output("[REBOOT] Target acknowledged; waiting for startup.");
						}

						if (!lineTruncated && rebootSent.HasValue && IsStartupObserved(line))
						{
							rebootSent = null;
							rebootAcknowledged = false;
							pciDeviceCount = 0;
							memory.Reset();
							hasPassMarker = false;
							hasFailMarker = false;
							output("[REBOOT] Target startup observed.");
						}

						if (!lineTruncated && IsPciDeviceRecord(line))
							pciDeviceCount++;

						if (!lineTruncated)
							memory.Observe(line);

						hasPassMarker |= line.Contains("##PASS##", StringComparison.OrdinalIgnoreCase) || line.Contains("BENCHMARKS,PASS", StringComparison.OrdinalIgnoreCase)
							|| !lineTruncated && IsBenchmarkPass(line);
						hasFailMarker |= line.Contains("##FAIL##", StringComparison.OrdinalIgnoreCase) || line.Contains("BENCHMARKS,FAIL", StringComparison.OrdinalIgnoreCase);
						output("[SERIAL] " + line);
						if (stopOnStartup && (startupCompletionEnabled?.Invoke() ?? true) && !lineTruncated && (IsStartupObserved(line) || line.Contains("##PASS##", StringComparison.OrdinalIgnoreCase)))
						{
							output("[SESSION] MOSA boot banner or completion marker observed.");
							return;
						}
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
			if (IsDebugSessionIdle(lastDebugActivity, elapsed) && networkIdleTime >= TimeSpan.FromSeconds(2))
			{
				lastDebugActivity = null;
				rebootSent = null;
				rebootAcknowledged = false;
				previousCountdown = null;
				serial.Write("\nMOSA.SHUTDOWN\n");
				shutdownSent = elapsed;
				output("[POWER] No debug activity for 10 minutes; requesting guest soft-off without cutting external power.");
			}

			if (shutdownSent.HasValue && elapsed - shutdownSent.Value >= TimeSpan.FromSeconds(3))
			{
				shutdownSent = null;
				output("[POWER] No shutdown acknowledgement within 3 seconds; no power cycle or external power-off will be attempted.");
			}

			var acknowledgementTimedOut = IsRebootAcknowledgementTimedOut(rebootSent, elapsed, rebootAcknowledged);
			if (acknowledgementTimedOut || (rebootAcknowledged && IsRebootTimedOut(rebootSent, elapsed, serialIdle, networkIdleTime)))
			{
				rebootSent = null;
				rebootAcknowledged = false;
				previousCountdown = null;
				var reason = acknowledgementTimedOut ? "No acknowledgement within 2 seconds" : "No activity for 30 seconds";
				if (powerCycle == null)
					output($"[REBOOT] {reason}; power-cycle manually.");
				else
				{
					output($"[REBOOT] {reason}; requesting one power cycle.");
					await powerCycle(token);
				}
			}
			else
			{
				var countdown = rebootAcknowledged ? GetRebootCountdown(rebootSent, elapsed, serialIdle, networkIdleTime) : null;
				if (countdown.HasValue && countdown != previousCountdown)
					output($"[REBOOT] No activity; recovery in {countdown.Value} seconds.");

				previousCountdown = countdown;
			}

			if (networkIdleTime < PowerSilenceThreshold)
				powerQuietReported = false;

			if (hasReceivedData && !powerQuietReported && IsPowerQuiet(serialIdle, networkIdleTime))
			{
				output("[POWER] Serial has been quiet for 30 seconds; power-off cannot be confirmed without a power sensor.");
				powerQuietReported = true;
			}

			if (elapsed >= nextStatus)
			{
				var status = GetStatus(portName, elapsed, pciDeviceCount, memory.Entries, memory.ExpectedEntries, memory.AvailableBytes, hasPassMarker, hasFailMarker, lastReceived);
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

	internal static string FormatFirstDataPreview(ReadOnlySpan<byte> data)
	{
		var hex = new StringBuilder();
		var ascii = new StringBuilder();
		var length = Math.Min(data.Length, 10);

		for (var i = 0; i < length; i++)
		{
			var value = data[i];
			if (i > 0)
				hex.Append(' ');

			hex.Append(value.ToString("X2"));
			switch (value)
			{
				case (byte)'\n': ascii.Append("\\n"); break;
				case (byte)'\r': ascii.Append("\\r"); break;
				case (byte)'\t': ascii.Append("\\t"); break;
				case (byte)'\\': ascii.Append("\\\\"); break;
				case (byte)'"': ascii.Append("\\\""); break;
				case >= 0x20 and <= 0x7E: ascii.Append((char)value); break;
				default: ascii.Append("\\x").Append(value.ToString("X2")); break;
			}
		}

		if (data.Length > length)
		{
			hex.Append(" ...");
			ascii.Append("...");
		}

		return $"Hex: {hex}; ASCII: \"{ascii}\"";
	}

	internal static void WriteCommandHelp(Action<string> output, bool interactive, bool powerCycle, bool wake, bool probe, bool manualPowerOn, bool powerOff)
	{
		if (!interactive)
		{
			output("[SERIAL] Press Ctrl+C to stop.");
			return;
		}

		output("[SERIAL] Commands: ? help; R reboot; S guest shutdown; I arm idle shutdown; C cancel timers; Ctrl+C stop.");
		if (powerCycle)
			output("[SERIAL] P: power cycle.");
		if (wake)
			output("[SERIAL] W: send Wake-on-LAN to all configured PXE targets.");
		if (probe)
			output("[SERIAL] A: probe known target IPv4 addresses using ARP; power state remains unconfirmed.");
		if (manualPowerOn)
			output("[SERIAL] N: turn external power on.");
		if (powerOff)
			output("[SERIAL] O: cut external power immediately (not guest shutdown; disables Wake-on-LAN until power is restored).");
	}

	internal static bool IsStartupObserved(string line)
	{
		if (line is "[Serial Debug]" or "Program::EntryPoint()" or "Nova Windows desktop started." or "Desktop first frame presented." or "##PASS##")
			return true;

		return TryParseM1(line, out var severity, out var component, out var eventName, out _) &&
			((severity == "I" && ((component == "serial" && eventName == "debug.enabled") || (component == "nova" && eventName == "desktop.frame.presented"))) ||
			 (severity == "D" && component == "boot" && eventName is "initialize.begin" or "initialize.complete" or "entrypoint.begin" or "entrypoint.complete"));
	}

	internal static bool IsPciDeviceRecord(string line)
	{
		if (line.StartsWith("PCI:", StringComparison.Ordinal))
			return true;

		return TryParseM1(line, out var severity, out var component, out var eventName, out var fields)
			&& severity == "I" && component == "pci" && eventName == "device.discovered"
			&& TryNumber(fields, "bus", out var bus) && bus <= byte.MaxValue
			&& TryNumber(fields, "slot", out var slot) && slot < 32
			&& TryNumber(fields, "function", out var function) && function < 8
			&& TryNumber(fields, "vendor", out var vendor) && vendor <= ushort.MaxValue
			&& TryNumber(fields, "device", out var device) && device <= ushort.MaxValue;
	}

	internal sealed class MemoryInventory
	{
		private readonly HashSet<ulong> slots = new();
		private bool legacyMap;
		private bool m1Map;

		internal int Entries { get; private set; }
		internal int? ExpectedEntries { get; private set; }
		internal ulong? AvailableBytes { get; private set; }

		internal void Reset()
		{
			slots.Clear();
			legacyMap = false;
			m1Map = false;
			Entries = 0;
			ExpectedEntries = null;
			AvailableBytes = null;
		}

		internal void Observe(string line)
		{
			if (TryParseM1(line, out var severity, out var component, out var eventName, out var fields))
			{
				if (component != "memory")
					return;

				if (severity == "I" && eventName == "boot_map.physical_end" && TryNumber(fields, "address", out var address))
					AvailableBytes = address;
				else if (severity == "D" && eventName == "boot_map.dump.begin" && TryNumber(fields, "entries", out var count) && count <= int.MaxValue)
				{
					slots.Clear();
					Entries = 0;
					ExpectedEntries = (int)count;
					legacyMap = false;
					m1Map = true;
				}
				else if (severity == "D" && eventName == "boot_map.dump.complete")
					m1Map = false;
				else if (severity == "D" && m1Map && TryNumber(fields, "slot", out var slot) && slot < (ulong)ExpectedEntries.Value)
				{
					var key = eventName switch
					{
						"boot_map.entry.start" => "address",
						"boot_map.entry.size" => "bytes",
						"boot_map.entry.type" => "type",
						_ => null
					};
					if (key != null && TryNumber(fields, key, out _) && slots.Add(slot))
						Entries++;
				}
				return;
			}

			if (line.StartsWith("M1 ", StringComparison.Ordinal))
				return;

			if (line.Contains("Available Memory:", StringComparison.Ordinal))
			{
				var separator = line.LastIndexOf(':');
				if (ulong.TryParse(line.AsSpan(separator + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes))
					AvailableBytes = bytes;
			}

			if (line.StartsWith("BootMemoryMap - Dump:", StringComparison.Ordinal))
			{
				legacyMap = true;
				m1Map = false;
				slots.Clear();
				Entries = 0;
				ExpectedEntries = null;
			}
			else if (legacyMap && line.StartsWith("Entries:", StringComparison.Ordinal))
			{
				if (int.TryParse(line.AsSpan("Entries:".Length).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count))
					ExpectedEntries = count;
			}
			else if (legacyMap && line.StartsWith("Start:", StringComparison.Ordinal))
				Entries++;
			else if (legacyMap && line.Length == 0)
				legacyMap = false;
		}
	}

	private static bool TryParseM1(string line, out string severity, out string component, out string eventName, out Dictionary<string, string> fields)
	{
		severity = component = eventName = null;
		fields = null;
		var match = M1RecordPattern.Match(line);
		if (!match.Success)
			return false;

		var parsedFields = new Dictionary<string, string>(StringComparer.Ordinal);
		var keys = match.Groups["key"].Captures;
		var values = match.Groups["value"].Captures;
		for (var index = 0; index < keys.Count; index++)
		{
			if (!parsedFields.TryAdd(keys[index].Value, values[index].Value))
				return false;
		}

		severity = match.Groups["severity"].Value;
		component = match.Groups["component"].Value;
		eventName = match.Groups["event"].Value;
		fields = parsedFields;
		return true;
	}

	private static bool TryNumber(Dictionary<string, string> fields, string key, out ulong value)
	{
		value = 0;
		if (!fields.TryGetValue(key, out var text))
			return false;

		return text.StartsWith("0x", StringComparison.Ordinal)
			? ulong.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)
			: ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
	}

	internal static bool IsShutdownAcknowledged(string line) => TryParseM1(line, out var severity, out var component, out var eventName, out _) &&
		severity == "I" && component == "nova" && eventName == "shutdown.accepted";

	internal static bool IsBenchmarkPass(string line) => TryParseM1(line, out var severity, out var component, out var eventName, out var fields)
		&& severity == "I" && component == "bench" && eventName == "completed" && fields.TryGetValue("result", out var result) && result == "pass";

	internal static bool CancelsRecovery(char? command) => command is 'c' or 's' or 'w' or 'a' or 'n' or 'o';

	internal static async Task ExecuteManualPowerAsync(bool turnOn, Func<CancellationToken, Task> action, Action<string> output, CancellationToken token)
	{
		if (action == null)
		{
			output("[POWER] External power control is available in remote-debug only.");
			return;
		}

		token.ThrowIfCancellationRequested();
		output(turnOn
			? "[POWER] External power on requested; idle shutdown and restart recovery are disabled."
			: "[POWER] Immediate external power off requested; idle shutdown and restart recovery are disabled. Wake-on-LAN requires restoring external power.");
		await action(token);
	}

	internal static bool IsDebugSessionIdle(TimeSpan? lastActivity, TimeSpan elapsed)
		=> lastActivity.HasValue && elapsed - lastActivity.Value >= TimeSpan.FromMinutes(10);

	internal static bool IsPowerQuiet(TimeSpan serialIdle, TimeSpan networkIdle)
		=> serialIdle >= PowerSilenceThreshold && networkIdle >= PowerSilenceThreshold;

	internal static bool IsRebootAcknowledged(string line)
		=> line == "MOSA.REBOOT: accepted" || (TryParseM1(line, out var severity, out var component, out var eventName, out _)
			&& severity == "I" && component == "nova" && eventName == "reboot.accepted");

	internal static bool IsRebootAcknowledgementTimedOut(TimeSpan? sent, TimeSpan elapsed, bool acknowledged)
		=> sent.HasValue && !acknowledged && elapsed - sent.Value >= TimeSpan.FromSeconds(2);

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
