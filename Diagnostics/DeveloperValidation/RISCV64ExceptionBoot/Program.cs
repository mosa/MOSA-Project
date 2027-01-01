// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

public static class Program
{
	private static int cleanupCount;

	public static void Main()
	{
		var result = Run();
		if (result == 42 && cleanupCount == 1)
		{
			WriteSuccess();
			new Pointer(0x100000).Store32(0, 0x5555);
		}
		else
		{
			WriteFailure();
			new Pointer(0x100000).Store32(0, 1);
		}

		while (true)
			Native.Nop();
	}

	private static int Run()
	{
		try
		{
			try
			{
				Smoke.Throw();
				return 0;
			}
			finally
			{
				cleanupCount++;
			}
		}
		catch (System.Exception)
		{
			return 42;
		}
	}

	private static void WriteSuccess()
	{
		var uart = new Pointer(0x10000000);
		uart.Store8(0, (byte)'M');
		uart.Store8(0, (byte)'O');
		uart.Store8(0, (byte)'S');
		uart.Store8(0, (byte)'A');
		uart.Store8(0, (byte)'-');
		uart.Store8(0, (byte)'R');
		uart.Store8(0, (byte)'V');
		uart.Store8(0, (byte)'6');
		uart.Store8(0, (byte)'4');
		uart.Store8(0, (byte)'-');
		uart.Store8(0, (byte)'E');
		uart.Store8(0, (byte)'X');
		uart.Store8(0, (byte)'\n');
	}

	private static void WriteFailure()
	{
		var uart = new Pointer(0x10000000);
		uart.Store8(0, (byte)'F');
		uart.Store8(0, (byte)'A');
		uart.Store8(0, (byte)'I');
		uart.Store8(0, (byte)'L');
		uart.Store8(0, (byte)'\n');
	}
}
