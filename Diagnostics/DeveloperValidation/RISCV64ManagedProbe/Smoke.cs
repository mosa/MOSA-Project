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
}
