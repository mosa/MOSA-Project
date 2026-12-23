// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.x86;

public static class Boot
{
	public static void Main()
	{
		Debug.WriteLine("Boot::Main()");
		Debug.WriteLine("MOSA x86 Kernel");

		var windows = BootOptions.IsValue("novaui", "windows");
		var consoleMode = BootOptions.IsValue("novaui", "consolemode");
		if (windows)
			Program.ShowDesktopStartup();

		var threadName = windows ? "Nova Desktop" : consoleMode ? "Nova Console" : "Nova Startup";
		Scheduler.CreateThread(Program.EntryPoint, threadName, windows ? SchedulerPriority.High : SchedulerPriority.Medium);
		Scheduler.Start();
		Debug.WriteLine("Nova scheduler stopped unexpectedly.");
		Debug.Fatal();
	}

	public static void ForceInclude()
	{
		Mosa.Kernel.BareMetal.x86.PlatformPlug.ForceInclude();
	}
}
