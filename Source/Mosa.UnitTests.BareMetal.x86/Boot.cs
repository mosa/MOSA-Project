// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Kernel.BareMetal.x86;
using Mosa.Runtime.Plug;
using Mosa.Runtime.x86;
using Mosa.UnitTests.Optimization;

namespace Mosa.UnitTests.BareMetal.x86;

public static class Boot
{
	private static int signalReceived;

	[Plug("Mosa.Runtime.StartUp::BootOptions")]
	public static void SetBootOptions()
	{
		BootSettings.EnableDebugOutput = false;
	}

	public static void Main()
	{
		IDT.SetInterruptHandler(VerifySignal);
		Native.Int(InterruptVector.UnitTestSignal);
		if (Interlocked.CompareExchange(ref signalReceived, 0, 0) == 0)
		{
			Debug.WriteLine("Unit test software interrupt was not dispatched");
			Debug.Fatal();
		}

		IDT.SetInterruptHandler(ProcessInterrupt);
		UnitTestEngine.Setup(SerialController.COM1);
		UnitTestEngine.EnterTestReadyLoop();
	}

	private static void VerifySignal(uint interrupt, uint errorCode)
	{
		if (interrupt == InterruptVector.UnitTestSignal)
			Interlocked.Exchange(ref signalReceived, 1);
	}

	private static void ProcessInterrupt(uint interrupt, uint errorCode) => UnitTestEngine.Process();

	private static void ForceLoad()
	{
		Division.DivisionBy7(1);
	}
}
