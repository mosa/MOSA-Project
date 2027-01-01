// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;

namespace Mosa.Utility.UnitTests;

internal static class QemuSupervisor
{
	public const string Command = "--qemu-supervisor";

	public static void Configure(ProcessStartInfo startInfo)
	{
		var qemuPath = startInfo.FileName;
		var qemuArguments = startInfo.Arguments;
		var assembly = typeof(QemuSupervisor).Assembly.Location;
		var executable = Path.Combine(Path.GetDirectoryName(assembly), "Mosa.Utility.UnitTests.exe");
		var useAppHost = OperatingSystem.IsWindows() && File.Exists(executable);
		var currentProcess = Environment.ProcessPath;
		var dotnetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
			?? (string.Equals(Path.GetFileNameWithoutExtension(currentProcess), "dotnet", StringComparison.OrdinalIgnoreCase) ? currentProcess : "dotnet");

		startInfo.FileName = useAppHost ? executable : dotnetHost;
		startInfo.Arguments = string.Empty;
		if (!useAppHost)
			startInfo.ArgumentList.Add(assembly);
		startInfo.ArgumentList.Add(Command);
		startInfo.ArgumentList.Add(qemuPath);
		startInfo.ArgumentList.Add(qemuArguments);
		startInfo.RedirectStandardInput = true;
	}

	public static int Run(string[] args)
	{
		if (args.Length != 3)
		{
			Console.Error.WriteLine("ERROR: QEMU supervisor requires an executable and its arguments.");
			return 1;
		}

		Console.CancelKeyPress += (_, e) => e.Cancel = true;

		using var qemu = new Process
		{
			StartInfo = new ProcessStartInfo
			{
				FileName = args[1],
				Arguments = args[2],
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardInput = true
			}
		};

		var started = false;
		try
		{
			qemu.Start();
			started = true;
			qemu.StandardInput.Close();

			var input = Console.OpenStandardInput().ReadAsync(new byte[1]).AsTask();
			var exit = qemu.WaitForExitAsync();
			Task.WhenAny(input, exit).GetAwaiter().GetResult();
			if (input.IsCompleted)
				input.GetAwaiter().GetResult();

			return qemu.HasExited ? qemu.ExitCode : 0;
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"ERROR: QEMU supervisor: {ex}");
			return 1;
		}
		finally
		{
			if (started && !qemu.HasExited)
			{
				try
				{
					qemu.Kill(true);
				}
				catch (InvalidOperationException) when (qemu.HasExited)
				{
				}
				qemu.WaitForExit();
			}
		}
	}
}
