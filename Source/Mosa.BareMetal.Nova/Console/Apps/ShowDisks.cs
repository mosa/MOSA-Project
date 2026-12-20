// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Disks;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class ShowDisks : IApp
{
	public string Name => "ShowDisks";

	public string Description => "Shows information about disk controllers and disks.";

	public void Execute() => Execute(new ReportOutput());

	public void Execute(ReportOutput output)
	{
		output.Write("> Probing for disk controllers...");
		var diskControllers = ConsoleMode.DeviceService.GetDevices<IDiskControllerDevice>();
		output.WriteLine("[Completed: " + diskControllers.Count + " found]");

		foreach (var device in diskControllers)
		{
			output.Write("  ");
			output.Bullet(ConsoleColor.Yellow);
			output.Write(" ");
			output.InBrackets(device.Name, ConsoleColor.White, ConsoleColor.Green);
			output.WriteLine();
		}

		output.Write("> Probing for disks...");
		var disks = ConsoleMode.DeviceService.GetDevices<IDiskDevice>();
		output.WriteLine("[Completed: " + disks.Count + " found]");

		foreach (var disk in disks)
		{
			output.Write("  ");
			output.Bullet(ConsoleColor.Yellow);
			output.Write(" ");
			output.InBrackets(disk.Name, ConsoleColor.White, ConsoleColor.Green);
			output.Write(" " + (disk.DeviceDriver as IDiskDevice).TotalBlocks + " blocks");
			output.WriteLine();
		}
	}
}
