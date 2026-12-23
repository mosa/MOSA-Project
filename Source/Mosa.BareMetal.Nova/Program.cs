// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Console;
using Mosa.BareMetal.Nova.Graphical;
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
		if (Platform.GetPlatformArchitecture() == PlatformArchitecture.X86 && BootOptions.IsValue("novaui", "windows"))
			WindowsDesktop.ShowLaunching();
	}

	public static void ShowDesktopStartup() => WindowsDesktop.ShowStartup();

	public static void EntryPoint()
	{
		Debug.WriteLine("Program::EntryPoint()");
		Debug.WriteLine(CpuInfo.FirmwareSummary);
		Debug.WriteLine(CpuInfo.OperatingSystemSummary);
		Debug.WriteLine("##PASS##");

		if (BootOptions.IsValue("network-probe", "1"))
			NetworkProbe.Start();

		if (Platform.GetPlatformArchitecture() == PlatformArchitecture.ARM32 || BootOptions.IsValue("novaui", "consolemode"))
			ConsoleMode.Initialize();
		else if (BootOptions.IsValue("novaui", "windows"))
			WindowsDesktop.Start();
		else
			Desktop.Start();
	}
}
