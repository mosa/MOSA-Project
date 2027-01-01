// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.RISCV64;

public static class Smoke
{
	public static int Add(int left, int right) => left + right;
	public static int AtomicAdd32(ref int location, int value) => System.Threading.Interlocked.Add(ref location, value);
	public static long AtomicAdd64(ref long location, long value) => System.Threading.Interlocked.Add(ref location, value);
	public static int AtomicCompareExchange32(ref int location, int value, int comparand)
		=> System.Threading.Interlocked.CompareExchange(ref location, value, comparand);
	public static long AtomicCompareExchange64(ref long location, long value, long comparand)
		=> System.Threading.Interlocked.CompareExchange(ref location, value, comparand);
	public static void Throw() => throw new System.Exception();
	public static int Finally(int value)
	{
		try { return value + 1; }
		finally { value++; }
	}
	public static ulong ReadMstatus() => Native.ReadCsrrw(0x300);
	public static void Stop() => Native.Ebreak();

	public static double FloatingPointArithmetic(double left, double right)
		=> (left + right) * (left - right) / right;

	public static double FloatingPointConstant() => 7.0 + 2.0;

	public static float FloatingPointSingle(float left, float right) => left * right + left / right;

	public static long ConvertDoubleToInt64(double value) => (long)value;

	public static double ConvertInt64ToDouble(long value) => (double)value;

	public static int CompareDouble(double left, double right)
		=> (left == right ? 1 : 0) | (left != right ? 2 : 0) | (left < right ? 4 : 0) |
			(left <= right ? 8 : 0) | (left > right ? 16 : 0) | (left >= right ? 32 : 0);

	public static double SquareRootDouble(double value) => System.Math.Sqrt(value);

	public static float SquareRootSingle(float value) => System.MathF.Sqrt(value);

	public static double RemainderDouble(double left, double right) => left % right;

	public static float RemainderSingle(float left, float right) => left % right;

	public static double FloorDouble(double value) => System.Math.Floor(value);

	public static double CeilingDouble(double value) => System.Math.Ceiling(value);

	public static float FloorSingle(float value) => System.MathF.Floor(value);

	public static float CeilingSingle(float value) => System.MathF.Ceiling(value);

	public static int MultiplyChecked32(int left, int right)
	{
		try { return checked(left * right); }
		catch (System.OverflowException) { return unchecked((int)0x5ADBEEF); }
	}

	public static long MultiplyChecked64(long left, long right)
	{
		try { return checked(left * right); }
		catch (System.OverflowException) { return unchecked((long)0x5ADBEEF); }
	}

	public static bool MonitorRecursion(object gate)
	{
		System.Threading.Monitor.Enter(gate);
		try
		{
			System.Threading.Monitor.Enter(gate);
			try { return true; }
			finally { System.Threading.Monitor.Exit(gate); }
		}
		finally
		{
			System.Threading.Monitor.Exit(gate);
		}
	}
}
