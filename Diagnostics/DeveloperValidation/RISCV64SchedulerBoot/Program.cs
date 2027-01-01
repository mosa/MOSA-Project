// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.RISCV64;
using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

public static class Program
{
	private static int firstRuns;
	private static int secondRuns;
	private static int firstDone;
	private static int instanceRuns;
	private static bool failed;
	private static Worker worker;

	public static void Main()
	{
		worker = new Worker();
		Scheduler.CreateThread(FirstWorker, "first");
		Scheduler.CreateThread(SecondWorker, "second");
		Scheduler.CreateThread(worker.Run, "instance");
		Scheduler.Start();
		Fail();
	}

	private sealed class Worker
	{
		private int expected = 37;

		public void Run()
		{
			if (expected != 37)
			{
				failed = true;
				return;
			}
			expected += 5;
			instanceRuns = expected;
		}
	}

	private static void FirstWorker()
	{
		for (var iteration = 0; iteration < 4; iteration++)
		{
			var value = iteration + 1.25f;
			Platform.Scheduler.Yield();
			if (value != iteration + 1.25f)
			{
				failed = true;
				break;
			}
			firstRuns++;
		}
		Complete(1);
	}

	private static void SecondWorker()
	{
		var initialTicks = Scheduler.ClockTicks;
		while (Scheduler.ClockTicks == initialTicks && !failed)
			Native.Nop();
		for (var iteration = 0; iteration < 4; iteration++)
		{
			var value = iteration + 9.5f;
			Platform.Scheduler.Yield();
			if (value != iteration + 9.5f)
			{
				failed = true;
				break;
			}
			secondRuns++;
		}
		Complete(2);
	}

	private static void Complete(int worker)
	{
		if (worker == 1)
		{
			firstDone = 1;
			return;
		}

		while (firstDone == 0 || instanceRuns == 0)
			Platform.Scheduler.Yield();
		var success = !failed && firstRuns == 4 && secondRuns == 4 && instanceRuns == 42 && Scheduler.ClockTicks != 0;
		Native.DisableInterrupts();
		if (success)
			WriteSuccess();
		else
			WriteLine("FAIL");
		new Pointer(0x100000).Store32(0, success ? 0x5555u : 1u);
		while (true)
			Native.Nop();
	}

	private static void Fail()
	{
		failed = true;
		Native.DisableInterrupts();
		WriteLine("FAIL");
		new Pointer(0x100000).Store32(0, 1);
		while (true)
			Native.Nop();
	}

	private static void WriteSuccess()
	{
		Write((byte)'M');
		Write((byte)'O');
		Write((byte)'S');
		Write((byte)'A');
		Write((byte)'-');
		Write((byte)'R');
		Write((byte)'V');
		Write((byte)'6');
		Write((byte)'4');
		Write((byte)'-');
		Write((byte)'S');
		Write((byte)'C');
		Write((byte)'H');
		Write((byte)'E');
		Write((byte)'D');
		Write((byte)'U');
		Write((byte)'L');
		Write((byte)'E');
		Write((byte)'R');
		Write((byte)'\n');
	}

	private static void Write(byte value) => new Pointer(0x10000000).Store8(0, value);

	private static void WriteLine(string value)
	{
		foreach (var character in value)
			Write((byte)character);
		Write((byte)'\n');
	}
}
