// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

namespace Mosa.Plug.Korlib.System.Threading.RISCV64;

[Mosa.Runtime.NoSafePoint]
public static class InterlockedPlug
{
	[Plug("System.Threading.Interlocked::CompareExchange")]
	internal static int CompareExchange(ref int location, int value, int comparand)
		=> Native.AtomicCompareExchange32(ref location, value, comparand);

	[Plug("System.Threading.Interlocked::CompareExchange")]
	internal static long CompareExchange(ref long location, long value, long comparand)
		=> Native.AtomicCompareExchange64(ref location, value, comparand);

	[Plug("System.Threading.Interlocked::CompareExchange")]
	public static IntPtr CompareExchange(ref IntPtr location, IntPtr value, IntPtr comparand)
		=> Native.AtomicCompareExchange64(ref location, value, comparand);

	[Plug("System.Threading.Interlocked::Exchange")]
	internal static int Exchange(ref int location, int value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange32(ref location, 0, 0);
			if (Native.AtomicCompareExchange32(ref location, value, current) == current)
				return current;
		}
	}

	[Plug("System.Threading.Interlocked::Exchange")]
	internal static long Exchange(ref long location, long value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange64(ref location, 0, 0);
			if (Native.AtomicCompareExchange64(ref location, value, current) == current)
				return current;
		}
	}

	[Plug("System.Threading.Interlocked::Exchange")]
	public static IntPtr Exchange(ref IntPtr location, IntPtr value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange64(ref location, IntPtr.Zero, IntPtr.Zero);
			if (Native.AtomicCompareExchange64(ref location, value, current) == current)
				return current;
		}
	}

	[Plug("System.Threading.Interlocked::ExchangeAdd")]
	internal static int ExchangeAdd(ref int location, int value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange32(ref location, 0, 0);
			if (Native.AtomicCompareExchange32(ref location, unchecked(current + value), current) == current)
				return current;
		}
	}

	[Plug("System.Threading.Interlocked::ExchangeAdd")]
	internal static long ExchangeAdd(ref long location, long value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange64(ref location, 0, 0);
			if (Native.AtomicCompareExchange64(ref location, unchecked(current + value), current) == current)
				return current;
		}
	}
}
