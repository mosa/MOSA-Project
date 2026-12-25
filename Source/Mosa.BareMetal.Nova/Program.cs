// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Console;
using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime.Plug;

namespace Mosa.BareMetal.Nova;

public static class Program
{
	[Plug("Mosa.Runtime.StartUp::BootOptions")]
	public static void SetBootOptions()
	{
		BootSettings.EnableDebugOutput = true;
	}

	[Plug("Mosa.Kernel.BareMetal.Startup::ShowStartupScreen")]
	public static void ShowLaunchingScreen()
	{
		if (Platform.GetPlatformArchitecture() == PlatformArchitecture.X86 && UseWindowsDesktop())
			WindowsDesktop.ShowLaunching();
	}

	public static bool UseWindowsDesktop() => BootOptions.IsValue("ui", "gui");

	public static bool UseConsole() => !UseWindowsDesktop();

	public static bool IsValidUserInterface()
	{
		var mode = BootOptions.GetValue("ui");
		return mode == null || mode == "gui" || mode == "console";
	}

	public static void ShowDesktopStartup() => WindowsDesktop.ShowStartup();

	public static void EntryPoint()
	{
		Debug.WriteLineM1("I", "boot", "entrypoint.started", "application", "nova");
		Debug.WriteLineM1("I", "cpu", "firmware.summary", "value", CpuInfo.FirmwareSummary);
		Debug.WriteLineM1("I", "cpu", "operating_system.summary", "value", CpuInfo.OperatingSystemSummary);
		Debug.WriteLineM1("I", "cpu", "topology.summary", "value", CpuInfo.ProcessorTopologySummary);

		if (!IsValidUserInterface())
		{
			Debug.WriteLineM1("E", "boot", "ui_mode.unsupported");
			HAL.Abort("Unsupported UI mode; use ui=gui or ui=console.");
		}

		if (BootOptions.IsValue("network-probe", "1"))
			NetworkProbe.Start();

		SerialCommands.Start();

		if (UseConsole())
			ConsoleMode.Initialize();
		else if (Platform.GetPlatformArchitecture() == PlatformArchitecture.ARM32 && !BootOptions.IsValue("experimental-arm32-desktop", "1"))
		{
			Debug.WriteLineM1("W", "boot", "ui_mode.unsupported", "arch", "arm32");
			HAL.Abort("ARM32 GUI requires experimental-arm32-desktop=1.");
		}
		else
			WindowsDesktop.Start();
	}
}
