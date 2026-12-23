// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Console.Apps;

namespace Mosa.BareMetal.Nova.Console;

public static class AppManager
{
	public static readonly IApp[] Applications =
	{
		new BootInfo(),
		new Clear(),
		new Credits(),
		new Help(),
		new Mem(),
		new Reboot(),
		new Shell(),
		new ShowCPU(),
		new ShowDisks(),
		new ShowFS(),
		new ShowISA(),
		new ShowPCI(),
		new ShowService(),
		new ShowThreads(),
		new Shutdown(),
		new Time()
	};

	public const string ReportCommands = "ShowCPU, ShowISA, ShowPCI, ShowDisks, ShowFS, ShowService, ShowThreads";

	public static bool ExecuteReport(string name, System.Action<string> write)
	{
		if (write == null)
			throw new System.ArgumentNullException(nameof(write));
		var output = new ReportOutput(write);
		switch (name.ToLower())
		{
			case "showcpu": new ShowCPU().Execute(output); break;
			case "showisa": new ShowISA().Execute(output); break;
			case "showpci": new ShowPCI().Execute(output); break;
			case "showdisks": new ShowDisks().Execute(output); break;
			case "showfs": new ShowFS().Execute(output); break;
			case "showservice": new ShowService().Execute(output); break;
			case "showthreads": new ShowThreads().Execute(output); break;
			default: return false;
		}
		return true;
	}

	public static bool Execute(string name)
	{
		foreach (var app in Applications)
		{
			if (app.Name.ToLower() == name.ToLower())
			{
				app.Execute();
				return true;
			}
		}

		return false;
	}
}
