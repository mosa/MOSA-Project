// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.UnitTests;

namespace Mosa.UnitTests.BareMetal.ARM64;

[NoSafePoint]
internal static class TerminationObserver
{
	private const uint DataRegister = 0x00;
	private const uint FlagRegister = 0x18;
	private const uint TransmitFifoFull = 1u << 5;
	private const ulong ResponseMagic = 0x4D4F000000000000ul;
	private const ulong TypeMask = 0x0000800000000000ul;
	private const ulong TraceMask = 0x000000FFFFFFFFFFul;

	private static bool armed;
	private static bool reported;
	private static bool overflow;
	private static ulong trace;
	private static int count;
	private static long expectedTypeHandle;
	private static uint activeTestID;
	private static Pointer uart;

	[Plug("Mosa.UnitTests.TerminationTrace::Arm")]
	public static void Arm(Type exceptionType, ulong initialTrace)
	{
		armed = false;
		reported = false;
		overflow = (initialTrace & ~TraceMask) != 0;
		trace = initialTrace & TraceMask;
		count = CountTags(trace);
		expectedTypeHandle = exceptionType.TypeHandle.Value.ToInt64();
		armed = !overflow;
	}

	[Plug("Mosa.UnitTests.TerminationTrace::Record")]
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

	[Plug("Mosa.Runtime.Internal::NotifyUnhandledException")]
	public static void Notify(Pointer exceptionObject)
	{
		if (activeTestID == 0 || !armed || reported || overflow)
			return;
		reported = true;

		var response = ResponseMagic | trace;
		if (exceptionObject.LoadPointer(-Pointer.Size).ToInt64() == expectedTypeHandle)
			response |= TypeMask;
		SendResponse(activeTestID, response);
	}

	internal static void BeginTest(uint id, Pointer serial)
	{
		activeTestID = id;
		uart = serial;
	}

	internal static void EndTest()
	{
		activeTestID = 0;
		armed = false;
		reported = false;
		overflow = false;
		trace = 0;
		count = 0;
		expectedTypeHandle = 0;
		uart = Pointer.Zero;
	}

	private static int CountTags(ulong value)
	{
		var tags = 0;
		while (value != 0)
		{
			if ((value & 0xFF) == 0 || tags == 5)
			{
				overflow = true;
				return tags;
			}
			tags++;
			value >>= 8;
		}
		return tags;
	}

	private static void SendResponse(uint id, ulong value)
	{
		Send32(id);
		Send32((uint)value);
		Send32((uint)(value >> 32));
	}

	private static void Send32(uint value)
	{
		SendByte((byte)value);
		SendByte((byte)(value >> 8));
		SendByte((byte)(value >> 16));
		SendByte((byte)(value >> 24));
	}

	private static void SendByte(byte value)
	{
		while ((uart.Load32(FlagRegister) & TransmitFifoFull) != 0) { }
		uart.Store32(DataRegister, value);
	}
}
