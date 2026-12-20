// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class ShowCPU : IApp
{
	public string Name => "ShowCPU";

	public string Description => "Shows firmware and OS processor counts.";

	public void Execute() => Execute(new ReportOutput());

	public void Execute(ReportOutput output)
	{
		output.WriteLine("> Probing for CPUs...");
		output.Write("  ");
		output.Bullet(ConsoleColor.Yellow);
		output.Write(" ");

		var color = output.ForegroundColor;
		output.ForegroundColor = ConsoleColor.Green;
		if (ProcessorInformation.IsAvailable)
		{
			var count = ProcessorInformation.FirmwareEnabled;
			output.WriteLine(count + (count == 1 ? " CPU core detected" : " CPU cores detected"));
		}
		else
		{
			output.WriteLine("CPU discovery unavailable");
		}
		output.ForegroundColor = color;

		output.WriteLine("    " + CpuInfo.OperatingSystemSummary);
	}
}
