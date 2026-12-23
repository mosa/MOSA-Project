// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.Starter.x86;

public static class Boot
{
	public static void Main()
	{
		Debug.WriteLine("Boot::Main()");
		Debug.WriteLine("MOSA x86 Kernel");

		Scheduler.CreateThread(Program.EntryPoint, "MOSA Starter");
		Scheduler.Start();
		Debug.WriteLine("MOSA Starter scheduler stopped unexpectedly.");
		Debug.Fatal();
	}
}
