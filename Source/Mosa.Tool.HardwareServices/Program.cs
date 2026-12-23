// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Net.NetworkInformation;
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
				default:
					throw new ArgumentException("Invalid command or arguments. Use --help for usage.");
			}
			return 0;
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			return 0;
		}
		catch (Exception ex) when (ex is ArgumentException or FormatException or IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException or HttpRequestException or System.Text.Json.JsonException or TaskCanceledException or NotSupportedException)
		{
			Console.Error.WriteLine($"Error: {ex.Message}");
			return 1;
		}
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
