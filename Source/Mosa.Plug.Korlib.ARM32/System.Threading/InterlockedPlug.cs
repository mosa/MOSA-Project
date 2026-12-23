// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.ARM32;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.Threading.ARM32;

[Mosa.Runtime.NoSafePoint]
public static class InterlockedPlug
{
	[Plug("System.Threading.Interlocked::CompareExchange")]
	internal static int CompareExchange(ref int location1, int value, int comparand)
	{
		return Native.AtomicCompareExchange32(ref location1, value, comparand);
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

	[Plug("System.Threading.Interlocked::CompareExchange")]
	public static IntPtr CompareExchange(ref IntPtr location1, IntPtr value, IntPtr comparand)
	{
		return Native.AtomicCompareExchange32(ref location1, value, comparand);
	}

	[Plug("System.Threading.Interlocked::CompareExchange")]
	internal static long CompareExchange(ref long location1, long value, long comparand)
	{
		throw new NotSupportedException("Atomic 64-bit interlocked operations are not implemented for ARM32");
	}
}
