// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Reflection;
using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal static class ConsoleLauncher
{
	public static void Launch(LabHost host)
	{
		if (!OperatingSystem.IsWindows())
		{
			host.Log.Write("console", "--console is unsupported on this platform.");
			return;
		}

		var executable = Environment.ProcessPath ?? throw new LabException("console-launch", "Cannot determine the lab executable path.");
		var address = ConnectAddress(host.Options.BindAddress);
		var start = CreateStartInfo(executable, Assembly.GetEntryAssembly()?.Location, address, host.BoundPort, host.Options.Automated);

		try
		{
			using var process = Process.Start(start) ?? throw new LabException("console-launch", "Could not start the connect console.");
			host.Log.Write("console", $"started connect console pid={process.Id} for {address}:{host.BoundPort}.");
		}
		catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
		{
			throw new LabException("console-launch", $"Could not start the connect console: {exception.Message}");
		}
	}

	private static string ConnectAddress(string address)
	{
		if (address == null || address == IPAddress.Any.ToString())
			return IPAddress.Loopback.ToString();

		return address == IPAddress.IPv6Any.ToString() ? IPAddress.IPv6Loopback.ToString() : address;
	}

	internal static ProcessStartInfo CreateStartInfo(string executable, string assembly, string address, int port, bool automated)
	{
		var start = new ProcessStartInfo(executable) { UseShellExecute = true };

		if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
			start.ArgumentList.Add(assembly ?? throw new LabException("console-launch", "Cannot determine the lab assembly path."));

		start.ArgumentList.Add("connect");
		start.ArgumentList.Add("--host");
		start.ArgumentList.Add(address);
		start.ArgumentList.Add("--port");
		start.ArgumentList.Add(port.ToString(System.Globalization.CultureInfo.InvariantCulture));

		if (automated)
			start.ArgumentList.Add("--exit-on-disconnect");

		return start;
	}
}
