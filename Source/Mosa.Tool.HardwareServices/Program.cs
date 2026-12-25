// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Mosa.Utility.HardwareServices;

namespace Mosa.Tool.HardwareServices;

internal static class Program
{
	private static readonly Stopwatch ElapsedStopwatch = Stopwatch.StartNew();
	private static readonly object OutputLock = new();

	private static async Task<int> Main(string[] args)
	{
		if (args.Length == 0 || args[0] is "-h" or "--help")
		{
			Output("Hardware services (run each service in a separate terminal):");
			Output("  tftp <bind-ip> <port> <read-only-directory>");
			Output("  proxydhcp <server-ip> <port> <boot-server-ip> <target-mac> <bios-file> <uefi-x64-file> [ipxe-file]");
			Output("  serial <port-name> <bind-ip> <tcp-port>");
			Output("  serial-monitor <port-name>");
			Output("  remote-debug <server-ip> <target-mac> <serial-port> <tftp-root> <bios-file> <uefi-x64-file> [ipxe-file] [--log file]");
			Output("  shelly <http://device-address/> <status|on|off>");
			Output("  wake [target-mac] [destination-ip [port [source-ip]]]");
			Output("  physical-tests <bind-ip> <target-mac> <serial-port> <ipxe-file> <memdisk-file> <new-run-directory> <test-filter> [optimization] [serial-tcp-port] [ready-timeout-seconds] [compile-timeout-seconds] [test-runner-dll]");
			return args.Length == 0 ? 1 : 0;
		}

		using var cancellation = new CancellationTokenSource();
		Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
		try
		{
				switch (args[0])
			{
				case "tftp" when args.Length == 4:
					await TftpServer.RunAsync(ParseAddress(args[1]), ParsePort(args[2]), args[3], Output, cancellation.Token);
					break;
				case "proxydhcp" when args.Length is 7 or 8:
					var mac = PhysicalAddress.Parse(args[4].Replace(":", "").Replace("-", ""));
					if (mac.GetAddressBytes().Length != 6)
						throw new ArgumentException("Target MAC must contain six bytes.");
					await ProxyDhcpServer.RunAsync(ParseAddress(args[1]), ParsePort(args[2]), ParseAddress(args[3]), mac, args[5], args[6], Output, cancellation.Token, args.Length == 8 ? args[7] : null);
					break;
				case "serial" when args.Length == 4:
					await SerialBridge.RunAsync(args[1], ParseAddress(args[2]), ParsePort(args[3]), Output, cancellation.Token);
					break;
				case "serial-monitor" when args.Length == 2:
					await SerialMonitor.RunAsync(args[1], Output, cancellation.Token, ReadCommandKey);
					break;
				case "remote-debug" when args.Length is >= 7 and <= 10:
					await RunRemoteDebugCommandAsync(args, cancellation.Token);
					break;
				case "physical-tests" when args.Length is >= 8 and <= 13:
					var physicalOptions = new PhysicalUnitTestOptions
					{
						Address = ParseAddress(args[1]),
						TargetMac = ParseWakeMac(args[2]),
						SerialPort = args[3],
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
				case "shelly" when args.Length == 3:
					var state = args[2] switch
					{
						"status" => await ShellyClient.GetStatusAsync(args[1], cancellation.Token),
						"on" => await ShellyClient.SetAsync(args[1], true, cancellation.Token),
						"off" => await ShellyClient.SetAsync(args[1], false, cancellation.Token),
						_ => throw new ArgumentException("Shelly action must be status, on, or off.")
					};
					Output($"Shelly switch 0: {(state ? "on" : "off")}");
					break;
				case "wake" when args.Length is >= 1 and <= 5:
					var hasMac = args.Length > 1 && !IsIPv4Address(args[1]);
					var optionsIndex = hasMac ? 2 : 1;
					if (args.Length > (hasMac ? 5 : 4))
						throw new ArgumentException("Too many Wake-on-LAN arguments.");
					var target = hasMac ? ParseWakeMac(args[1]) : GetWakeTargetMac();
					var port = args.Length > optionsIndex + 1 ? ParsePort(args[optionsIndex + 1]) : 9;
					if (args.Length == optionsIndex)
					{
						var sent = await WakeOnLan.SendOnDefaultNetworksAsync(target, 9, cancellation.Token);
						Output($"Wake-on-LAN packet sent on {sent} local network(s); target wake-up is not confirmed.");
					}
					else
					{
						var destination = ParseAddress(args[optionsIndex]);
						var source = args.Length > optionsIndex + 2 ? ParseAddress(args[optionsIndex + 2]) : IPAddress.Any;
						await WakeOnLan.SendAsync(target, destination, port, source, cancellation.Token);
						Output("Wake-on-LAN packet sent; target wake-up is not confirmed.");
					}
					Output($"Target MAC: {BitConverter.ToString(target.GetAddressBytes()).Replace('-', ':')}");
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

	private static async Task RunRemoteDebugCommandAsync(string[] args, CancellationToken token)
	{
		var logOptionIndex = Array.IndexOf(args, "--log", 1);
		var positionalArgumentCount = logOptionIndex < 0 ? args.Length : logOptionIndex;
		if (positionalArgumentCount is not (7 or 8) || (logOptionIndex >= 0 && logOptionIndex != args.Length - 2))
			throw new ArgumentException("Usage: remote-debug <server-ip> <target-mac> <serial-port> <tftp-root> <bios-file> <uefi-x64-file> [ipxe-file] [--log file]");

		var logPath = logOptionIndex < 0 ? null : Path.GetFullPath(args[logOptionIndex + 1]);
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
				ParseAddress(args[1]), ParseWakeMac(args[2]), args[3], args[4], args[5], args[6], positionalArgumentCount == 8 ? args[7] : null, token);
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

	private static async Task RunRemoteDebugSessionAsync(IPAddress address, PhysicalAddress targetMac, string serialPort, string tftpRoot, string biosFile, string uefiFile, string ipxeFile, CancellationToken token)
	{
		Output($"[SESSION] Starting TFTP on UDP 69, ProxyDHCP on UDP 67 and 4011, and serial monitor on {serialPort}.");
		using var session = CancellationTokenSource.CreateLinkedTokenSource(token);
		var lastNetworkActivity = Stopwatch.GetTimestamp();
		void NetworkActivity() => Interlocked.Exchange(ref lastNetworkActivity, Stopwatch.GetTimestamp());

		var tasks = new Task[]
		{
			TftpServer.RunAsync(address, 69, tftpRoot, Output, session.Token, NetworkActivity),
			ProxyDhcpServer.RunAsync(address, 67, address, targetMac, biosFile, uefiFile, Output, session.Token, ipxeFile, NetworkActivity),
			ProxyDhcpServer.RunAsync(address, 4011, address, targetMac, biosFile, uefiFile, Output, session.Token, ipxeFile, NetworkActivity),
			SerialMonitor.RunAsync(serialPort, Output, session.Token, ReadCommandKey, PowerCycleAsync, () => Stopwatch.GetElapsedTime(Interlocked.Read(ref lastNetworkActivity)), PowerOnAsync, PowerOffAsync)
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

	private static PhysicalAddress GetWakeTargetMac()
	{
		if (!OperatingSystem.IsWindows())
			throw new InvalidOperationException("Pass the target MAC on the command line when the Windows registry is unavailable.");

		using var key = Registry.CurrentUser.OpenSubKey(@"Software\Mosa", false);
		var value = key?.GetValue("DebugDeviceMAC", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
		if (string.IsNullOrWhiteSpace(value))
			throw new InvalidOperationException("Pass the target MAC or set DebugDeviceMAC under HKCU\\Software\\Mosa.");

		return ParseWakeMac(value);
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

		return Console.ReadKey(true).Key switch
		{
			ConsoleKey.R => 'r',
			ConsoleKey.P => 'p',
			ConsoleKey.I => 'i',
			ConsoleKey.C => 'c',
			_ => '\0'
		};
	}

	private static Task PowerCycleAsync(CancellationToken token) => SendPowerCommandsAsync(["off", "on"], token);

	private static Task PowerOnAsync(CancellationToken token) => SendPowerCommandsAsync(["on"], token);

	private static Task PowerOffAsync(CancellationToken token) => SendPowerCommandsAsync(["off"], token);

	private static async Task SendPowerCommandsAsync(string[] actions, CancellationToken token)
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
			foreach (var action in actions)
			{
				var payload = new { action, device = "MOSA Device Power Switch" };
				using var content = new StringContent(System.Text.Json.JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
				using var response = await client.PostAsync(uri, content, token);
				if (!response.IsSuccessStatusCode)
					throw new InvalidOperationException($"Power {action} request failed: HTTP {(int)response.StatusCode}; endpoint details suppressed.");

				Output($"[POWER] Power {action} POST succeeded; automation execution and actual power state are unconfirmed.");
				if (action == "off")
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
