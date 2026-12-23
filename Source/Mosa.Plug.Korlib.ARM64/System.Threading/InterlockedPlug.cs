// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.ARM64;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.Threading.ARM64;

[Mosa.Runtime.NoSafePoint]
public static class InterlockedPlug
{
	[Plug("System.Threading.Interlocked::CompareExchange")]
	internal static int CompareExchange(ref int location1, int value, int comparand)
	{
		return Native.AtomicCompareExchange32(ref location1, value, comparand);
	}

	[Plug("System.Threading.Interlocked::CompareExchange")]
	internal static long CompareExchange(ref long location1, long value, long comparand)
	{
		return Native.AtomicCompareExchange64(ref location1, value, comparand);
	}

	[Plug("System.Threading.Interlocked::CompareExchange")]
	public static IntPtr CompareExchange(ref IntPtr location1, IntPtr value, IntPtr comparand)
	{
		return Native.AtomicCompareExchange64(ref location1, value, comparand);
	}

	[Plug("System.Threading.Interlocked::Exchange")]
	internal static int Exchange(ref int location1, int value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange32(ref location1, 0, 0);
			if (Native.AtomicCompareExchange32(ref location1, value, current) == current)
				return current;
			Native.Yield();
		}
	}

	[Plug("System.Threading.Interlocked::Exchange")]
	internal static long Exchange(ref long location1, long value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange64(ref location1, 0, 0);
			if (Native.AtomicCompareExchange64(ref location1, value, current) == current)
				return current;
			Native.Yield();
		}
	}

	[Plug("System.Threading.Interlocked::Exchange")]
	public static IntPtr Exchange(ref IntPtr location1, IntPtr value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange64(ref location1, IntPtr.Zero, IntPtr.Zero);
			if (Native.AtomicCompareExchange64(ref location1, value, current) == current)
				return current;
			Native.Yield();
		}
	}

	[Plug("System.Threading.Interlocked::ExchangeAdd")]
	internal static int ExchangeAdd(ref int location1, int value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange32(ref location1, 0, 0);
			if (Native.AtomicCompareExchange32(ref location1, unchecked(current + value), current) == current)
				return current;
			Native.Yield();
		}
	}

	[Plug("System.Threading.Interlocked::ExchangeAdd")]
	internal static long ExchangeAdd(ref long location1, long value)
	{
		while (true)
		{
			var current = Native.AtomicCompareExchange64(ref location1, 0, 0);
			if (Native.AtomicCompareExchange64(ref location1, unchecked(current + value), current) == current)
				return current;
			Native.Yield();
		}
	}
}
