// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.RISCV64;

public static class Boot
{
	public static void Main()
	{
		Debug.WriteLineM1("I", "boot", "kernel.entry", "arch", "riscv64");
		Scheduler.CreateThread(Program.EntryPoint, "Nova Console");
		Scheduler.Start();
		Debug.WriteLineM1("E", "scheduler", "stopped", "arch", "riscv64");
		Debug.Fatal();
	}
}
