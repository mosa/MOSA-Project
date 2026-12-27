// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Mosa.Compiler.Common.Configuration;
using Mosa.Utility.Configuration;
using Mosa.Utility.HardwareDebugger;

namespace Mosa.Tool.HardwareDebugger;

internal static class Program
{
	private static readonly Stopwatch ElapsedStopwatch = Stopwatch.StartNew();
	private static readonly object OutputLock = new();
	private static readonly List<Argument> CommandLineMap =
	[
		new Argument { Name = "tftp", Setting = Name.HardwareDebugger_Command, Value = "tftp" },
		new Argument { Name = "proxydhcp", Setting = Name.HardwareDebugger_Command, Value = "proxydhcp" },
		new Argument { Name = "serial", Setting = Name.HardwareDebugger_Command, Value = "serial" },
		new Argument { Name = "serial-monitor", Setting = Name.HardwareDebugger_Command, Value = "serial-monitor" },
		new Argument { Name = "remote-debug", Setting = Name.HardwareDebugger_Command, Value = "remote-debug" },
		new Argument { Name = "raspberry-pi", Setting = Name.HardwareDebugger_Command, Value = "raspberry-pi" },
		new Argument { Name = "arp", Setting = Name.HardwareDebugger_Command, Value = "arp" },
		new Argument { Name = "wake", Setting = Name.HardwareDebugger_Command, Value = "wake" },
		new Argument { Name = "physical-tests", Setting = Name.HardwareDebugger_Command, Value = "physical-tests" },
		new Argument { Name = "-h", Setting = Name.HardwareDebugger_Help, Value = "true" },
		new Argument { Name = "--help", Setting = Name.HardwareDebugger_Help, Value = "true" },
		new Argument { Name = "--log", Setting = Name.HardwareDebugger_LogFile, IsList = true },
		new Argument { Name = "--image", Setting = Name.HardwareDebugger_ImageFile, IsList = true },
		new Argument { Name = "--timeout", Setting = Name.HardwareDebugger_Timeout, IsList = true }
	];

	private static async Task<int> Main(string[] args)
	{
		if (args.Length == 0)
		{
			WriteHelp();
			return 1;
		}

		using var cancellation = new CancellationTokenSource();
		Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
		try
		{
			var mosaSettings = new MosaSettings();
			mosaSettings.LoadArguments(args, CommandLineMap, Name.HardwareDebugger_Arguments);
			if (mosaSettings.HardwareDebuggerHelp)
			{
				WriteHelp();
				return 0;
			}

			if (string.IsNullOrWhiteSpace(mosaSettings.HardwareDebuggerCommand))
				throw new ArgumentException("A HardwareDebugger command is required. Use --help for usage.");

			args = [mosaSettings.HardwareDebuggerCommand, .. (mosaSettings.HardwareDebuggerArguments ?? [])];
			args = NormalizeSerialArguments(args, mosaSettings.HardwareDebuggerSerialPort);

			switch (args[0])
			{
				case "tftp" when args.Length == 4:
					await TftpServer.RunAsync(ParseAddress(args[1]), ParsePort(args[2]), args[3], Output, cancellation.Token);
					break;
				case "proxydhcp" when args.Length is 7 or 8:
					var mac = ProxyDhcpServer.ParseTargetMacs(args[4]);
					await ProxyDhcpServer.RunAsync(ParseAddress(args[1]), ParsePort(args[2]), ParseAddress(args[3]), mac, args[5], args[6], Output, cancellation.Token, args.Length == 8 ? args[7] : null);
					break;
				case "serial" when args.Length == 4:
					await SerialBridge.RunAsync(GetSerialPort(mosaSettings, args[1]), ParseAddress(args[2]), ParsePort(args[3]), Output, cancellation.Token);
					break;
				case "serial-monitor" when args.Length == 2:
					await SerialMonitor.RunAsync(GetSerialPort(mosaSettings, args[1]), Output, cancellation.Token, ReadCommandKey);
					break;
				case "remote-debug" when args.Length is 7 or 8:
					await RunRemoteDebugCommandAsync(args, cancellation.Token, mosaSettings);
					break;
				case "raspberry-pi" when args.Length is 4 or 5:
					await RunRaspberryPiCommandAsync(args, cancellation.Token, mosaSettings);
					break;
				case "physical-tests" when args.Length is >= 8 and <= 13:
					var physicalOptions = new PhysicalUnitTestOptions
					{
						Address = ParseAddress(args[1]),
						TargetMac = ParseWakeMac(args[2]),
						SerialPort = GetSerialPort(mosaSettings, args[3]),
						IpxeFile = args[4],
						MemdiskFile = args[5],
						OutputDirectory = args[6],
						TestFilter = args[7],
						Optimization = args.Length > 8 ? int.Parse(args[8]) : 0,
						SerialTcpPort = args.Length > 9 ? ParsePort(args[9]) : 4000,
						ReadyTimeoutSeconds = args.Length > 10 ? int.Parse(args[10]) : 300,
						CompileTimeoutSeconds = args.Length > 11 ? int.Parse(args[11]) : 900,
						HardwareTool = typeof(Program).Assembly.Location,
						TestRunner = args.Length > 12 ? args[12] : Path.Combine(AppContext.BaseDirectory, "Mosa.Utility.UnitTests.dll")
					};

					await PhysicalUnitTestSession.RunAsync(physicalOptions, Output, cancellation.Token);
					break;
				case "arp" when args.Length is 2 or 3:
					var arpTarget = ParseAddress(args[1]);
					var arpMac = await ArpProbe.ResolveAsync(arpTarget, args.Length == 3 ? ParseAddress(args[2]) : IPAddress.Any, cancellation.Token);
					Output(arpMac == null
						? $"[ARP] {arpTarget}: no address resolved; power state is unknown."
						: $"[ARP] {arpTarget}: resolved {arpMac}; possibly cached, proxied or NIC-offloaded. OS activity and power state are unconfirmed.");
					break;
				case "wake" when args.Length is >= 1 and <= 5:
					var hasMac = args.Length > 1 && !IsIPv4Address(args[1]);
					var optionsIndex = hasMac ? 2 : 1;
					if (args.Length > (hasMac ? 5 : 4))
						throw new ArgumentException("Too many Wake-on-LAN arguments.");
					var targets = hasMac ? ProxyDhcpServer.ParseTargetMacs(args[1]) : GetWakeTargetMacs(mosaSettings);
					var port = args.Length > optionsIndex + 1 ? ParsePort(args[optionsIndex + 1]) : 9;
					if (args.Length == optionsIndex)
						await WakeTargetsAsync(targets, cancellation.Token);
					else
					{
						var destination = ParseAddress(args[optionsIndex]);
						var source = args.Length > optionsIndex + 2 ? ParseAddress(args[optionsIndex + 2]) : IPAddress.Any;
						foreach (var target in targets)
						{
							await WakeOnLan.SendAsync(target, destination, port, source, cancellation.Token);
							Output($"Wake-on-LAN packet sent to {target}; target wake-up is not confirmed.");
						}
					}
					break;
				default:
					throw new ArgumentException("Invalid command or arguments. Use --help for usage.");
			}
			return 0;
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			return args[0] == "physical-tests" ? 1 : 0;
		}
		catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException or HttpRequestException or System.Text.Json.JsonException or TaskCanceledException or NotSupportedException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception or AggregateException)
		{
			Output($"Error: {ex.Message}");
			return 1;
		}
	}

	private static void WriteHelp()
	{
		Output("Hardware services (run each service in a separate terminal):");
		Output("  tftp <bind-ip> <port> <read-only-directory>");
		Output("  proxydhcp <server-ip> <port> <boot-server-ip> <target-mac[,target-mac...]> <bios-file> <uefi-x64-file> [ipxe-file]");
		Output("  serial <port-name> <bind-ip> <tcp-port>");
		Output("  serial-monitor <port-name> (or serial-monitor -serial <port-name>)");
		Output("  remote-debug <server-ip> <target-mac[,target-mac...]> <serial-port> <tftp-root> <bios-file> <uefi-x64-file> [ipxe-file] [--log file]");
		Output("  raspberry-pi <server-ip> <target-mac> [serial-port] <tftp-root> [--image arm32-image] [--timeout seconds] [--log file]");
		Output("  -serial <port-name> overrides the COM port for serial commands; -settings <file> loads MosaSettings.");
		Output("  arp <target-ip> [source-ip]");
		Output("  wake [target-mac[,target-mac...]] [destination-ip [port [source-ip]]]");
		Output("  physical-tests <bind-ip> <target-mac> [serial-port] <ipxe-file> <memdisk-file> <new-run-directory> <test-filter> [optimization] [serial-tcp-port] [ready-timeout-seconds] [compile-timeout-seconds] [test-runner-dll]");
	}

	private static string[] NormalizeSerialArguments(string[] args, string serialPort)
	{
		if (string.IsNullOrWhiteSpace(serialPort) || args.Length == 0)
			return args;

		var serialArgumentIndex = args[0] switch
		{
			"serial" when args.Length == 3 => 1,
			"serial-monitor" when args.Length == 1 => 1,
			"remote-debug" when args.Length == 6 => 3,
			"raspberry-pi" when args.Length == 4 => 3,
			"physical-tests" when args.Length == 7 => 3,
			_ => -1
		};

		if (serialArgumentIndex < 0)
			return args;

		var normalized = args.ToList();
		normalized.Insert(serialArgumentIndex, serialPort);
		return normalized.ToArray();
	}

	private static string GetSingleOption(MosaSettings settings, string settingName, string optionName)
	{
		var values = settings.Settings.GetValueList(settingName);
		if (values == null || values.Count == 0)
			return null;
		if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]))
			throw new ArgumentException($"{optionName} must be specified once with a non-empty value.");

		return values[0];
	}

	private static string GetSerialPort(MosaSettings settings, string positionalPort)
	{
		return settings.HardwareDebuggerSerialPort ?? positionalPort;
	}

	private static string GetSerialPort(string serialPortOverride, string positionalPort)
	{
		return serialPortOverride ?? positionalPort;
	}

	private static async Task RunRemoteDebugCommandAsync(string[] args, CancellationToken token, MosaSettings settings)
	{
		if (args.Length is not (7 or 8))
			throw new ArgumentException("Usage: remote-debug <server-ip> <target-mac> <serial-port> <tftp-root> <bios-file> <uefi-x64-file> [ipxe-file] [--log file]");

		var logValue = GetSingleOption(settings, Name.HardwareDebugger_LogFile, "--log");
		var logPath = logValue == null ? null : Path.GetFullPath(logValue);
		var previousOutput = Console.Out;
		StreamWriter logWriter = null;
		TeeTextWriter teeWriter = null;

		try
		{
			if (logPath != null)
			{
				logWriter = new StreamWriter(new FileStream(logPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
				teeWriter = new TeeTextWriter(previousOutput, logWriter);
				Console.SetOut(teeWriter);
				Output($"[SESSION] Capturing output in {logPath}");
			}

			await RunRemoteDebugSessionAsync(
				ParseAddress(args[1]), ProxyDhcpServer.ParseTargetMacs(args[2]), GetSerialPort(settings, args[3]), args[4], args[5], args[6], args.Length == 8 ? args[7] : null, token);
		}
		finally
		{
			Console.SetOut(previousOutput);
			if (teeWriter != null)
				teeWriter.Dispose();
			else
				logWriter?.Dispose();
		}
	}

	private static async Task RunRaspberryPiCommandAsync(string[] args, CancellationToken token, MosaSettings settings)
	{
		if (args.Length is not (4 or 5))
			throw new ArgumentException("Usage: raspberry-pi <server-ip> <target-mac> [serial-port] <tftp-root> [--image arm32-image] [--timeout seconds] [--log file]");

		var imagePath = GetSingleOption(settings, Name.HardwareDebugger_ImageFile, "--image");
		var logPath = GetSingleOption(settings, Name.HardwareDebugger_LogFile, "--log");
		var timeoutValue = GetSingleOption(settings, Name.HardwareDebugger_Timeout, "--timeout");
		var timeout = TimeSpan.FromMinutes(5);
		if (timeoutValue != null)
		{
			if (!int.TryParse(timeoutValue, out var seconds) || seconds is < 1 or > 2_147_483)
				throw new ArgumentException("Timeout must be between 1 and 2147483 seconds.");
			timeout = TimeSpan.FromSeconds(seconds);
		}

		var address = ParseAddress(args[1]);
		var targetMac = ProxyDhcpServer.ParseTargetMacs(args[2]);
		if (targetMac.Length != 1)
			throw new ArgumentException("raspberry-pi requires exactly one target MAC.");

		if (logPath == null)
			logPath = Path.Combine(Environment.CurrentDirectory, $"raspberry-pi-{DateTime.Now:yyyyMMdd-HHmmss-fff}.log");
		logPath = Path.GetFullPath(logPath);
		var previousOutput = Console.Out;
		StreamWriter logWriter = null;
		TeeTextWriter teeWriter = null;
		try
		{
			logWriter = new StreamWriter(new FileStream(logPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
			teeWriter = new TeeTextWriter(previousOutput, logWriter);
			Console.SetOut(teeWriter);
			Output($"[SESSION] Capturing output in {logPath}");

			var tftpRoot = args.Length == 5 ? args[4] : args[3];
			if (imagePath != null)
			{
				RaspberryPiBootBundle.CopyKernelImage(imagePath, tftpRoot);
				Output("[BUNDLE] Copied ARM32 image to kernel7.img.");
			}

			var missing = RaspberryPiBootBundle.Check(tftpRoot);
			if (missing.Count != 0)
			{
				foreach (var item in missing)
					Output($"[BUNDLE] Missing {item}.");
				throw new InvalidOperationException("Raspberry Pi boot bundle validation failed.");
			}

			Output("[BUNDLE] Raspberry Pi boot bundle validated.");
			var serialPort = args.Length == 5 ? args[3] : settings.HardwareDebuggerSerialPort;
			await RunRaspberryPiSessionAsync(address, targetMac[0], serialPort, tftpRoot, timeout, token);
		}
		finally
		{
			Console.SetOut(previousOutput);
			if (teeWriter != null)
				teeWriter.Dispose();
			else
				logWriter?.Dispose();
		}
	}

	private static async Task RunRaspberryPiSessionAsync(IPAddress address, PhysicalAddress targetMac, string serialPort, string tftpRoot, TimeSpan timeout, CancellationToken token)
	{
		Output($"[SESSION] Starting TFTP on UDP 69, ProxyDHCP on UDP 67, and serial monitor on {serialPort}.");
		using var session = CancellationTokenSource.CreateLinkedTokenSource(token);
		var lastNetworkActivity = Stopwatch.GetTimestamp();
		var bootCycleCompleted = 0;
		void NetworkActivity() => Interlocked.Exchange(ref lastNetworkActivity, Stopwatch.GetTimestamp());
		var tftpReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var proxyReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void TftpOutput(string message)
		{
			Output(message);
			if (message.StartsWith("[TFTP] Listening on ", StringComparison.Ordinal))
				tftpReady.TrySetResult();
		}
		void ProxyOutput(string message)
		{
			Output(message);
			if (message.StartsWith("[PROXYDHCP] Listening on ", StringComparison.Ordinal))
				proxyReady.TrySetResult();
		}

		var tftpTask = TftpServer.RunAsync(address, 69, tftpRoot, TftpOutput, session.Token, NetworkActivity);
		var proxyTask = ProxyDhcpServer.RunRaspberryPiAsync(address, 67, address, targetMac, ProxyOutput, session.Token, NetworkActivity);
		var serialTask = SerialMonitor.RunAsync(serialPort, Output, session.Token, ReadCommandKey, PowerCycleAsync,
			() => Stopwatch.GetElapsedTime(Interlocked.Read(ref lastNetworkActivity)),
			wake: token => WakeTargetsAsync([targetMac], token),
			probe: token => ProbeTargetsAsync([targetMac], address, token),
			manualPowerOn: PowerOnAsync,
			powerOff: PowerOffAsync,
			stopOnStartup: true,
			startupCompletionEnabled: () => Volatile.Read(ref bootCycleCompleted) != 0);
		var tasks = new Task[] { tftpTask, proxyTask, serialTask };

		try
		{
			var ready = Task.WhenAll(tftpReady.Task, proxyReady.Task);
			var runningTask = Task.WhenAny(tasks);
			var startup = await Task.WhenAny(ready, runningTask);
			if (startup != ready)
			{
				var stopped = await runningTask;
				await stopped;
				throw new InvalidOperationException("Raspberry Pi boot services stopped before startup completed.");
			}

			await ready;
			Output("[POWER] Requesting a target power cycle.");
			await PowerCycleAsync(token, () => Volatile.Write(ref bootCycleCompleted, 1));
			var timeoutTask = Task.Delay(timeout, token);
			var completed = await Task.WhenAny(serialTask, tftpTask, proxyTask, timeoutTask);
			if (completed == timeoutTask)
			{
				if (!token.IsCancellationRequested)
					Output($"[SESSION] Timed out after {timeout.TotalSeconds:F0} seconds.");
			}
			else if (completed == serialTask)
			{
				await serialTask;
			}
			else
			{
				await completed;
				throw new InvalidOperationException("A Raspberry Pi boot service stopped unexpectedly.");
			}
		}
		finally
		{
			session.Cancel();
			try
			{
				await Task.WhenAll(tasks);
			}
			catch (OperationCanceledException) when (session.IsCancellationRequested)
			{
			}
			Output("[SESSION] Raspberry Pi boot services stopped.");
		}
	}

	private static async Task RunRemoteDebugSessionAsync(IPAddress address, PhysicalAddress[] targetMac, string serialPort, string tftpRoot, string biosFile, string uefiFile, string ipxeFile, CancellationToken token)
	{
		Output($"[SESSION] Starting TFTP on UDP 69, ProxyDHCP on UDP 67 and 4011, and serial monitor on {serialPort}.");
		var singleTarget = targetMac.Length == 1;
		if (!singleTarget)
			Output("[POWER] Multiple PXE targets: automatic power-on and power-cycle control are disabled; N/O explicitly operate the configured shared power switch, not a selected MAC. Serial commands address only the connected COM target.");
		using var session = CancellationTokenSource.CreateLinkedTokenSource(token);
		var lastNetworkActivity = Stopwatch.GetTimestamp();
		void NetworkActivity() => Interlocked.Exchange(ref lastNetworkActivity, Stopwatch.GetTimestamp());

		var tasks = new Task[]
		{
			TftpServer.RunAsync(address, 69, tftpRoot, Output, session.Token, NetworkActivity),
			ProxyDhcpServer.RunAsync(address, 67, address, targetMac, biosFile, uefiFile, Output, session.Token, ipxeFile, NetworkActivity),
			ProxyDhcpServer.RunAsync(address, 4011, address, targetMac, biosFile, uefiFile, Output, session.Token, ipxeFile, NetworkActivity),
			SerialMonitor.RunAsync(serialPort, Output, session.Token, ReadCommandKey, singleTarget ? PowerCycleAsync : null, () => Stopwatch.GetElapsedTime(Interlocked.Read(ref lastNetworkActivity)), singleTarget ? PowerOnAsync : null, token => WakeTargetsAsync(targetMac, token), token => ProbeTargetsAsync(targetMac, address, token), PowerOnAsync, PowerOffAsync)
		};

		try
		{
			await Task.WhenAny(tasks);
			session.Cancel();
			await Task.WhenAll(tasks);
		}
		finally
		{
			session.Cancel();
			Output("[SESSION] Remote debug services stopped.");
		}
	}

	private static async Task ProbeTargetsAsync(PhysicalAddress[] targets, IPAddress source, CancellationToken token)
	{
		IPAddress[] addresses;
		try
		{
			addresses = ArpProbe.FindCachedAddresses(targets);
		}
		catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
		{
			Output($"[ARP] Cache query error: {ex.Message} Power state is unknown; monitoring continues.");
			return;
		}

		if (addresses.Length == 0)
		{
			Output("[ARP] No cached IPv4 address for configured targets; use arp <target-ip> [source-ip]. Power state is unknown.");
			return;
		}

		foreach (var address in addresses)
		{
			try
			{
				var mac = await ArpProbe.ResolveAsync(address, source, token);
				if (mac == null)
					Output($"[ARP] {address}: no address resolved; power state is unknown.");
				else if (!targets.Contains(mac))
					Output($"[ARP] {address}: resolved a different MAC; not evidence for a configured target.");
				else
					Output($"[ARP] {address}: resolved configured target {mac}; possibly cached, proxied or NIC-offloaded. OS activity and power state are unconfirmed.");
			}
			catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
			{
				Output($"[ARP] {address}: probe error: {ex.Message} Power state is unknown; monitoring continues.");
			}
		}
	}

	private static async Task WakeTargetsAsync(IEnumerable<PhysicalAddress> targets, CancellationToken token)
	{
		foreach (var target in targets)
		{
			var sent = await WakeOnLan.SendOnDefaultNetworksAsync(target, 9, token);
			Output($"[WAKE] Magic packet sent to {target} on {sent} local network(s); target wake-up is not confirmed.");
		}
	}

	private static PhysicalAddress[] GetWakeTargetMacs(MosaSettings settings)
	{
		var value = settings.HardwareDebuggerTargetMac;
		if (string.IsNullOrWhiteSpace(value))
			throw new InvalidOperationException("Pass the target MAC or set DebugDeviceMAC under HKCU\\Software\\Mosa.");

		return ProxyDhcpServer.ParseTargetMacs(value);
	}

	private static bool IsIPv4Address(string value)
	{
		return IPAddress.TryParse(value, out var address) && address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
	}

	private static PhysicalAddress ParseWakeMac(string value)
	{
		var normalized = value.Replace(":", "").Replace("-", "");
		if (normalized.Length != 12 || !Regex.IsMatch(normalized, "\\A[0-9a-fA-F]{12}\\z", RegexOptions.CultureInvariant))
			throw new ArgumentException("Target MAC must contain six hexadecimal bytes.");

		var mac = PhysicalAddress.Parse(normalized);
		var bytes = mac.GetAddressBytes();
		if ((bytes[0] & 1) != 0 || Array.TrueForAll(bytes, b => b == 0))
			throw new ArgumentException("Target MAC must be a nonzero unicast address.");
		return mac;
	}

	private static IPAddress ParseAddress(string value)
	{
		if (!IPAddress.TryParse(value, out var address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
			throw new ArgumentException($"Expected an IPv4 address: {value}");
		return address;
	}

	private static int ParsePort(string value)
	{
		if (!int.TryParse(value, out var port) || port is < 1 or > 65535)
			throw new ArgumentException($"Invalid port: {value}");
		return port;
	}

	private static char ReadCommandKey()
	{
		if (Console.IsInputRedirected || !Console.KeyAvailable)
			return '\0';

		var key = Console.ReadKey(true);
		if (key.KeyChar == '?')
			return '?';

		return key.Key switch
		{
			ConsoleKey.R => 'r',
			ConsoleKey.P => 'p',
			ConsoleKey.I => 'i',
			ConsoleKey.C => 'c',
			ConsoleKey.S => 's',
			ConsoleKey.W => 'w',
			ConsoleKey.A => 'a',
			ConsoleKey.N => 'n',
			ConsoleKey.O => 'o',
			_ => '\0'
		};
	}

	private static Task PowerCycleAsync(CancellationToken token) => SendPowerCommandsAsync(["off", "on"], token);

	private static Task PowerCycleAsync(CancellationToken token, Action powerOnCompleted) => SendPowerCommandsAsync(["off", "on"], token, powerOnCompleted);

	private static Task PowerOnAsync(CancellationToken token) => SendPowerCommandsAsync(["on"], token);

	private static Task PowerOffAsync(CancellationToken token) => SendPowerCommandsAsync(["off"], token);

	private static async Task SendPowerCommandsAsync(string[] actions, CancellationToken token, Action powerOnCompleted = null)
	{
		if (!OperatingSystem.IsWindows())
			throw new PlatformNotSupportedException("Power control requires Windows registry configuration.");

		using var key = Registry.CurrentUser.OpenSubKey(@"Software\Mosa", false);
		var endpoint = key?.GetValue("DebugHAPowerURL", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
		if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
			throw new InvalidOperationException("The power-cycle endpoint is missing or invalid; endpoint details suppressed.");

		using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
		try
		{
			for (var index = 0; index < actions.Length; index++)
			{
				var action = actions[index];
				var payload = new { action, device = "MOSA Device Power Switch" };
				using var content = new StringContent(System.Text.Json.JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
				using var response = await client.PostAsync(uri, content, token);
				if (!response.IsSuccessStatusCode)
					throw new InvalidOperationException($"Power {action} request failed: HTTP {(int)response.StatusCode}; endpoint details suppressed.");

				Output($"[POWER] Power {action} POST succeeded; automation execution and actual power state are unconfirmed.");
				if (action == "on")
					powerOnCompleted?.Invoke();
				if (action == "off" && index + 1 < actions.Length && actions[index + 1] == "on")
				{
					Output("[POWER] Waiting 3 seconds before requesting power on.");
					await Task.Delay(TimeSpan.FromSeconds(3), token);
				}
			}
		}
		catch (HttpRequestException)
		{
			throw new InvalidOperationException("Power-cycle request failed; endpoint details suppressed.");
		}
		catch (OperationCanceledException) when (!token.IsCancellationRequested)
		{
			throw new TimeoutException("Power-cycle request timed out; endpoint details suppressed.");
		}
	}

	private static void Output(string status)
	{
		lock (OutputLock)
			Console.WriteLine($"{ElapsedStopwatch.Elapsed.TotalSeconds:00.00} | {status}");
	}
}
