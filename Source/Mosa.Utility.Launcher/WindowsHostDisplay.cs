// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Globalization;

namespace Mosa.Utility.Launcher;

internal static class WindowsHostDisplay
{
	internal static (int Width, int Height) GetScreenSize(bool fullScreen)
	{
		var area = fullScreen ? "Bounds" : "WorkingArea";
		var output = RunPowerShell($"Add-Type -AssemblyName System.Windows.Forms; $screen = [System.Windows.Forms.Screen]::PrimaryScreen; if ($null -eq $screen) {{ throw 'No primary display is available.' }}; Write-Output ($screen.{area}.Width.ToString() + ',' + $screen.{area}.Height.ToString())");
		var dimensions = output.Trim().Split(',');
		if (dimensions.Length != 2 || !int.TryParse(dimensions[0], NumberStyles.None, CultureInfo.InvariantCulture, out var width)
			|| !int.TryParse(dimensions[1], NumberStyles.None, CultureInfo.InvariantCulture, out var height) || width <= 0 || height <= 0)
			throw new InvalidOperationException("Unable to determine the primary display size: " + output);
		return (width, height);
	}

	internal static void PositionWindow(Process process, int width, int height, bool positionBeforeResize = false)
	{
		RunPowerShell($$"""
			Add-Type -AssemblyName System.Windows.Forms
			Add-Type -AssemblyName UIAutomationClient
			Add-Type -AssemblyName UIAutomationTypes
			$screen = [System.Windows.Forms.Screen]::PrimaryScreen
			if ($null -eq $screen) { throw 'No primary display is available.' }
			$process = Get-Process -Id {{process.Id}}
			$deadline = [DateTime]::UtcNow.AddSeconds(15)
			do {
				$process.Refresh()
				if ($process.HasExited) { throw 'QEMU exited before creating its window.' }
				if ($process.MainWindowHandle -ne [IntPtr]::Zero) { break }
				Start-Sleep -Milliseconds 100
			} while ([DateTime]::UtcNow -lt $deadline)
			if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw 'Timed out waiting for the QEMU window.' }
			$window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
			$pattern = $window.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
			if (-not $pattern.Current.CanMove) { throw 'The QEMU window cannot be moved.' }
			$area = $screen.WorkingArea
			if ({{(positionBeforeResize ? "$true" : "$false")}}) {
				$x = $area.Left + [Math]::Max(0, ($area.Width - {{width}}) / 2)
				$y = $area.Top + [Math]::Max(0, ($area.Height - {{height}}) / 2)
				$pattern.Move($x, $y)
			}
			$deadline = [DateTime]::UtcNow.AddSeconds(30)
			$matchedSize = $false
			do {
				$process.Refresh()
				if ($process.HasExited) { throw 'QEMU exited before reaching its initial display size.' }
				$bounds = $window.Current.BoundingRectangle
				$matchedSize = $bounds.Width -ge {{width}} -and $bounds.Width -le ({{width}} + 128) -and
					$bounds.Height -ge {{height}} -and $bounds.Height -le ({{height}} + 128)
				if ($matchedSize) { break }
				Start-Sleep -Milliseconds 100
			} while ([DateTime]::UtcNow -lt $deadline)
			$x = $area.Left + [Math]::Max(0, ($area.Width - $bounds.Width) / 2)
			$y = $area.Top + [Math]::Max(0, ($area.Height - $bounds.Height) / 2)
			$pattern.Move($x, $y)
			if (-not $matchedSize) { throw 'QEMU did not reach the requested initial display size; its current window was centered instead.' }
			""");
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
