// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.x86;

public static class Boot
{
	public static void Main()
	{
		Debug.WriteLineM1("I", "boot", "kernel.entry", "arch", "x86");

		var windows = Program.UseWindowsDesktop();
		var consoleMode = Program.UseConsole();
		if (windows)
			Program.ShowDesktopStartup();

		var threadName = windows ? "Nova Desktop" : consoleMode ? "Nova Console" : "Nova Startup";
		Scheduler.CreateThread(Program.EntryPoint, threadName, windows ? SchedulerPriority.High : SchedulerPriority.Medium);
		Scheduler.Start();
		Debug.WriteLineM1("E", "scheduler", "stopped", "arch", "x86");
		Debug.Fatal();
	}

	public static void ForceInclude()
	{
		Mosa.Kernel.BareMetal.x86.PlatformPlug.ForceInclude();
	}
}
