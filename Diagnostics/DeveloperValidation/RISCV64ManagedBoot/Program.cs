// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

public static class Program
{
	private static int atomic32 = -1;
	private static long atomic64 = 0x1122334455667788;

	public static void Main()
	{
		var result = Smoke.Add(20, 22);
		Native.ReadCsrrw(0x100);
		var old32 = Smoke.AtomicCompareExchange32(ref atomic32, 42, -1);
		var mismatch32 = Smoke.AtomicCompareExchange32(ref atomic32, 99, -1);
		var old64 = Smoke.AtomicCompareExchange64(ref atomic64, 0x223344, 0x1122334455667788);
		var success = result == 42;
		success &= old32 == -1;
		success &= atomic32 == 42;
		success &= mismatch32 == 42;
		success &= old64 == 0x1122334455667788;
		success &= atomic64 == 0x223344;
		success &= Smoke.FloatingPointConstant() == 9.0;
		success &= Smoke.FloatingPointArithmetic(7.0, 2.0) == 22.5;
		success &= Smoke.FloatingPointSingle(7.0f, 2.0f) == 17.5f;
		success &= Smoke.ConvertDoubleToInt64(-42.75) == -42;
		success &= Smoke.ConvertInt64ToDouble(42) == 42.0;
		success &= Smoke.CompareDouble(2.0, 3.0) == 2 + 4 + 8;
		success &= Smoke.CompareDouble(double.NaN, 3.0) == 2;
		success &= Smoke.SquareRootDouble(9.0) == 3.0;
		success &= Smoke.SquareRootSingle(9.0f) == 3.0f;
		success &= Smoke.RemainderDouble(7.5, 2.0) == 1.5;
		success &= Smoke.RemainderSingle(-7.5f, 2.0f) == -1.5f;
		success &= Smoke.FloorDouble(-1.25) == -2.0;
		success &= Smoke.CeilingDouble(-1.25) == -1.0;
		success &= Smoke.FloorDouble(1.75) == 1.0;
		success &= Smoke.CeilingDouble(1.25) == 2.0;
		success &= Smoke.FloorDouble(4503599627370496d) == 4503599627370496d;
		success &= double.IsNaN(Smoke.FloorDouble(double.NaN));
		success &= double.IsPositiveInfinity(Smoke.CeilingDouble(double.PositiveInfinity));
		success &= Smoke.FloorSingle(-1.25f) == -2.0f;
		success &= Smoke.CeilingSingle(1.25f) == 2.0f;
		success &= Smoke.FloorSingle(8388608f) == 8388608f;
		success &= float.IsNaN(Smoke.FloorSingle(float.NaN));
		success &= BitConverter.DoubleToInt64Bits(Smoke.CeilingDouble(-0.5)) == long.MinValue;
		success &= BitConverter.SingleToInt32Bits(Smoke.CeilingSingle(-0.5f)) == int.MinValue;
		success &= Smoke.MultiplyChecked32(7, 6) == 42;
		success &= Smoke.MultiplyChecked32(int.MaxValue, 2) == unchecked((int)0x5ADBEEF);
		success &= Smoke.MultiplyChecked32(int.MinValue, -1) == unchecked((int)0x5ADBEEF);
		success &= Smoke.MultiplyChecked64(7L, 6L) == 42L;
		success &= Smoke.MultiplyChecked64(long.MaxValue, 2L) == 0x5ADBEEF;
		success &= Smoke.MultiplyChecked64(long.MinValue, -1L) == 0x5ADBEEF;
		success &= Smoke.MonitorRecursion(new object());
		if (success)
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
		uart.Store8(0, (byte)'M');
		uart.Store8(0, (byte)'A');
		uart.Store8(0, (byte)'N');
		uart.Store8(0, (byte)'A');
		uart.Store8(0, (byte)'G');
		uart.Store8(0, (byte)'E');
		uart.Store8(0, (byte)'D');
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
