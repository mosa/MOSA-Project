// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class ShowISA : IApp
{
	public string Name => "ShowISA";

	public string Description => "Shows information about ISA devices.";

	public void Execute() => Execute(new ReportOutput());

	public void Execute(ReportOutput output)
	{
		output.Write("> Probing for ISA devices...");

		var isaDevices = ConsoleMode.DeviceService.GetAllDevices(DeviceBusType.ISA);
		output.WriteLine("[Completed: " + isaDevices.Count + " found]");

		foreach (var device in isaDevices)
		{
			output.Write("  ");
			output.Bullet(ConsoleColor.Yellow);
			output.Write(" ");
			output.InBrackets(device.Name, ConsoleColor.White, ConsoleColor.Green);
			output.WriteLine();
		}
	}
}
