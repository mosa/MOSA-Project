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
		var diskControllers = ConsoleMode.DeviceService.GetDevices<IDiskControllerDevice>();
		output.WriteLine("Disk controllers (" + diskControllers.Count + "):");

		foreach (var device in diskControllers)
		{
			output.Write("  ");
			output.Bullet(ConsoleColor.Yellow);
			output.Write(" ");
			output.InBrackets(device.Name, ConsoleColor.White, ConsoleColor.Green);
			output.WriteLine();
		}

		var disks = ConsoleMode.DeviceService.GetDevices<IDiskDevice>();
		output.WriteLine("Disks (" + disks.Count + "):");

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
