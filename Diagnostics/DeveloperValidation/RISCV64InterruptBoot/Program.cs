// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.RISCV64;
using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

public static class Program
{
	private static uint externalHandlerCalls;
	private static byte received;

	public static void Main()
	{
		Platform.Setup(new Pointer(0));
		Platform.Initialize();
		InterruptController.Initialize();
		InterruptController.SetHandler(OnInterrupt);
		InterruptController.InitializeRouting();
		Native.EnableInterrupts();

		var start = Native.ReadCsrrw(0xC01);
		while (Native.ReadCsrrw(0xC01) - start < 1000000)
			Native.Nop();

		var ticks = InterruptController.GetTimerTickCount();
		var saved = Native.SaveAndDisableInterrupts();
		var stateValid = (Native.ReadCsrrw(0x100) & 2) == 0;
		Native.RestoreInterrupts(saved);
		stateValid &= (Native.ReadCsrrw(0x100) & 2) != 0;

		InterruptController.EnableUartInterruptForProbe(true);
		WriteLine("READY");
		start = Native.ReadCsrrw(0xC01);
		while (externalHandlerCalls == 0 && Native.ReadCsrrw(0xC01) - start < 1000000)
			Native.Nop();
		Native.DisableInterrupts();
		InterruptController.EnableUartInterruptForProbe(false);

		var success = ticks != 0 && stateValid && externalHandlerCalls == 1 && received == (byte)'X';
		WriteLine(success ? "MOSA-RV64-IRQ" : "FAIL");
		new Pointer(0x100000).Store32(0, success ? 0x5555 : 1);
		while (true)
			Native.Nop();
	}

	private static void OnInterrupt(uint interrupt, uint error)
	{
		if (interrupt != 10)
			return;
		externalHandlerCalls++;
		received = SerialController.ReadDataRegister();
	}

	private static void Write(byte value) => new Pointer(0x10000000).Store8(0, value);

	private static void WriteLine(string value)
	{
		foreach (var character in value)
			Write((byte)character);
		Write((byte)'\n');
	}
}
