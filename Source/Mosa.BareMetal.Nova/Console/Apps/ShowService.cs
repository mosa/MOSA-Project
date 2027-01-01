// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class ShowService : IApp
{
	public string Name => "ShowService";

	public string Description => "Shows registered kernel services.";

	public void Execute() => Execute(new ReportOutput());

	public void Execute(ReportOutput output)
	{
		var manager = Kernel.BareMetal.Kernel.ServiceManager
			?? throw new InvalidOperationException("Nova service manager is unavailable.");
		var services = manager.GetAllServices();
		output.WriteLine("Services (" + services.Count + "):");
		foreach (var service in services)
		{
			output.Write("  ");
			output.Bullet(ConsoleColor.Yellow);
			output.Write(" ");
			output.InBrackets(service.GetType().Name, ConsoleColor.White, ConsoleColor.Green);
			output.WriteLine();
		}
	}
}
