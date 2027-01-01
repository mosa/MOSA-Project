// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests;

/// <summary>Records cleanup order for opt-in unhandled-dispatch observation tests.</summary>
public static class TerminationTrace
{
	private static readonly object SyncRoot = new();

	public const ulong ResponseMagic = 0x4D4F000000000000ul;
	public const ulong TypeMask = 0x0000800000000000ul;
	public const ulong TraceMask = 0x000000FFFFFFFFFFul;

	private static bool armed;
	private static bool reported;
	private static ulong trace;
	private static int count;
	private static bool overflow;
	private static Type expectedException;

	public static bool IsArmed => armed && !reported && !overflow;
	public static ulong Trace => trace & TraceMask;
	public static Type ExpectedException => expectedException;
	public static bool Overflow => overflow;

	public static void Arm<TException>(ulong initialTrace = 0) where TException : Exception
	{
		Arm(typeof(TException), initialTrace);
	}

	public static void Arm(Type exceptionType, ulong initialTrace)
	{
		Reset();
		if ((initialTrace & ~TraceMask) != 0)
			throw new ArgumentOutOfRangeException(nameof(initialTrace));
		var initialCount = CountTags(initialTrace);
		trace = initialTrace;
		count = initialCount;
		expectedException = exceptionType;
		armed = true;
	}

	public static void Record(byte tag)
	{
		if (!armed || reported)
			return;
		if (tag == 0 || count >= 5)
		{
			overflow = true;
			return;
		}

		trace |= (ulong)tag << (count * 8);
		count++;
	}

	public static bool TryBeginReport()
	{
		if (!IsArmed)
			return false;
		reported = true;
		return true;
	}

	public static void Reset()
	{
		armed = false;
		reported = false;
		trace = 0;
		count = 0;
		overflow = false;
		expectedException = null;
	}

	public static void ValidateDeclaredTrace(ulong value)
	{
		if (value == 0 || (value & ~TraceMask) != 0)
			throw new ArgumentOutOfRangeException(nameof(value));
		CountTags(value);
	}

	public static void ExecuteIsolated(Action action)
	{
		lock (SyncRoot)
			action();
	}

	private static int CountTags(ulong value)
	{
		var count = 0;
		while (value != 0)
		{
			if ((value & 0xFF) == 0 || count == 5)
				throw new ArgumentException("Cleanup trace tags must be contiguous, nonzero, and limited to five.", nameof(value));
			count++;
			value >>= 8;
		}
		return count;
	}
}
