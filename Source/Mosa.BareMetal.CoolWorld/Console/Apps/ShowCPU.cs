// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.CoolWorld.Console.Apps;

public class ShowCPU : IApp
{
	public string Name => "ShowCPU";

	public string Description => "Shows firmware and OS processor counts.";

	public void Execute()
	{
		System.Console.WriteLine("> Probing for CPUs...");
		System.Console.Write("  ");
		ConsoleMode.Bullet(ConsoleColor.Yellow);
		System.Console.Write(" ");

		var color = System.Console.ForegroundColor;
		System.Console.ForegroundColor = ConsoleColor.Green;
		if (ProcessorInformation.IsAvailable)
		{
			var count = ProcessorInformation.FirmwareEnabled;
			System.Console.WriteLine(count + (count == 1 ? " CPU core detected" : " CPU cores detected"));
		}
		else
		{
			System.Console.WriteLine("CPU discovery unavailable");
		}
		System.Console.ForegroundColor = color;

		System.Console.WriteLine("    " + CpuInfo.OperatingSystemSummary);
	}
}
