// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Globalization;

namespace Mosa.Utility.Launcher;

internal static class WindowsHostDisplay
{
	internal static (int Width, int Height) GetScreenSize()
	{
		var output = RunPowerShell("Add-Type -AssemblyName System.Windows.Forms; $screen = [System.Windows.Forms.Screen]::PrimaryScreen; if ($null -eq $screen) { throw 'No primary display is available.' }; Write-Output ($screen.Bounds.Width.ToString() + ',' + $screen.Bounds.Height.ToString())");
		var dimensions = output.Trim().Split(',');
		if (dimensions.Length != 2 || !int.TryParse(dimensions[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width)
			|| !int.TryParse(dimensions[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height) || width <= 0 || height <= 0)
			throw new InvalidOperationException("Unable to determine the primary display size: " + output);
		return (width, height);
	}

	private static string RunPowerShell(string script)
	{
		var startInfo = new ProcessStartInfo
		{
			FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		};
		startInfo.ArgumentList.Add("-NoProfile");
		startInfo.ArgumentList.Add("-NonInteractive");
		startInfo.ArgumentList.Add("-Command");
		startInfo.ArgumentList.Add("$ErrorActionPreference = 'Stop'; " + script);
		using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Unable to start Windows PowerShell for display information.");
		var output = process.StandardOutput.ReadToEndAsync();
		var errors = process.StandardError.ReadToEndAsync();
		if (!process.WaitForExit(40000))
		{
			process.Kill();
			process.WaitForExit();
			throw new TimeoutException("Timed out waiting for Windows display information.");
		}
		if (process.ExitCode != 0)
			throw new InvalidOperationException("Windows display operation failed: " + errors.GetAwaiter().GetResult());
		return output.GetAwaiter().GetResult();
	}
}
