// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Mosa.Utility.HardwareServices;

namespace Mosa.Tool.HardwareServices;

internal static class Program
{
	private static async Task<int> Main(string[] args)
	{
		if (args.Length == 0 || args[0] is "-h" or "--help")
		{
			Console.WriteLine("Hardware services (run each service in a separate terminal):");
			Console.WriteLine("  tftp <bind-ip> <port> <read-only-directory>");
			Console.WriteLine("  proxydhcp <server-ip> <port> <boot-server-ip> <target-mac> <bios-file> <uefi-x64-file> [ipxe-file]");
			Console.WriteLine("  serial <port-name> <bind-ip> <tcp-port>");
			Console.WriteLine("  shelly <http://device-address/> <status|on|off>");
			Console.WriteLine("  wake [target-mac] [destination-ip [port [source-ip]]]");
			Console.WriteLine("  physical-tests <bind-ip> <target-mac> <serial-port> <ipxe-file> <memdisk-file> <new-run-directory> <test-filter> [optimization] [serial-tcp-port] [ready-timeout-seconds] [compile-timeout-seconds] [test-runner-dll]");
			return args.Length == 0 ? 1 : 0;
		}

		using var cancellation = new CancellationTokenSource();
		Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
		try
		{
			switch (args[0])
			{
				case "tftp" when args.Length == 4:
					await TftpServer.RunAsync(ParseAddress(args[1]), ParsePort(args[2]), args[3], cancellation.Token);
					break;
				case "proxydhcp" when args.Length is 7 or 8:
					var mac = PhysicalAddress.Parse(args[4].Replace(":", "").Replace("-", ""));
					if (mac.GetAddressBytes().Length != 6)
						throw new ArgumentException("Target MAC must contain six bytes.");
					await ProxyDhcpServer.RunAsync(ParseAddress(args[1]), ParsePort(args[2]), ParseAddress(args[3]), mac, args[5], args[6], cancellation.Token, args.Length == 8 ? args[7] : null);
					break;
				case "serial" when args.Length == 4:
					await SerialBridge.RunAsync(args[1], ParseAddress(args[2]), ParsePort(args[3]), cancellation.Token);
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

					await PhysicalUnitTestSession.RunAsync(physicalOptions, Console.WriteLine, cancellation.Token);
					break;
				case "shelly" when args.Length == 3:
					var state = args[2] switch
					{
						"status" => await ShellyClient.GetStatusAsync(args[1], cancellation.Token),
						"on" => await ShellyClient.SetAsync(args[1], true, cancellation.Token),
						"off" => await ShellyClient.SetAsync(args[1], false, cancellation.Token),
						_ => throw new ArgumentException("Shelly action must be status, on, or off.")
					};
					Console.WriteLine($"Shelly switch 0: {(state ? "on" : "off")}");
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
						Console.WriteLine($"Wake-on-LAN packet sent on {sent} local network(s); target wake-up is not confirmed.");
					}
					else
					{
						var destination = ParseAddress(args[optionsIndex]);
						var source = args.Length > optionsIndex + 2 ? ParseAddress(args[optionsIndex + 2]) : IPAddress.Any;
						await WakeOnLan.SendAsync(target, destination, port, source, cancellation.Token);
						Console.WriteLine("Wake-on-LAN packet sent; target wake-up is not confirmed.");
					}
					Console.WriteLine($"Target MAC: {BitConverter.ToString(target.GetAddressBytes()).Replace('-', ':')}");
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
			Console.Error.WriteLine($"Error: {ex.Message}");
			return 1;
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
}
