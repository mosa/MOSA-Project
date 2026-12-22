// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.x86;

public static class Boot
{
	public static void Main()
	{
		Debug.WriteLine("Boot::Main()");
		Debug.WriteLine("MOSA x86 Kernel");

		if (BootOptions.IsValue("novaui", "windows"))
		{
			Program.ShowDesktopStartup();
			Scheduler.CreateThread(Program.EntryPoint, "Nova Desktop");
			Scheduler.Start();
			Debug.WriteLine("Nova Windows scheduler stopped unexpectedly.");
			Debug.Fatal();
			return;
		}

		if (BootOptions.IsValue("novaui", "consolemode") && BootSettings.EnableSecondaryProcessors)
		{
			Scheduler.CreateThread(Program.EntryPoint, "Nova Console");
			Scheduler.Start();
			Debug.WriteLine("Nova Console scheduler stopped unexpectedly.");
			Debug.Fatal();
			return;
		}

		Program.EntryPoint();
	}

	public static void ForceInclude()
	{
		Mosa.Kernel.BareMetal.x86.PlatformPlug.ForceInclude();
	}
}
