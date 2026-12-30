// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using Mosa.Runtime;

namespace Mosa.UnitTests.BareMetal.ARM64;

public static class UnitTestEngine
{
	private const int BatchCapacity = 1000;
	private const int PayloadSize = 56;
	private const int HeaderSize = 16;
	private static byte[] payload;
	private static uint[] batchIds;
	private static int[] batchLengths;
	private static Pointer serial;
	private static int payloadOffset;
	private static uint id;
	private static int length;

	[StructLayout(LayoutKind.Explicit)]
	private struct FloatingPointBits
	{
		[FieldOffset(0)] public float Single;
		[FieldOffset(0)] public double Double;
		[FieldOffset(0)] public uint Word;
		[FieldOffset(0)] public ulong Wide;
	}

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
	private static extern uint Call32(ulong address, ulong a, ulong b, ulong c, ulong d, ulong e);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
	private static extern ulong Call64(ulong address, ulong a, ulong b, ulong c, ulong d, ulong e);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
	private static extern float CallR4(ulong address, ulong a, ulong b, ulong c, ulong d, ulong e);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
	private static extern double CallR8(ulong address, ulong a, ulong b, ulong c, ulong d, ulong e);

	[DllImport("Mosa.Compiler.ARM64.Intrinsic::UnitTestCall")]
	private static extern void CallVoid(ulong address, ulong a, ulong b, ulong c, ulong d, ulong e);

	public static void Run(Pointer uart)
	{
		serial = uart;
		payload = new byte[BatchCapacity * PayloadSize];
		batchIds = new uint[BatchCapacity];
		batchLengths = new int[BatchCapacity];
		SendReady();
		ReceiveFrame(true);
		if (id != 0 || length != 0)
			HaltInvalidFrame();

		while (true)
		{
			payloadOffset = 0;
			ReceiveFrame(false);
			if (id != 0 || length != 4)
				HaltInvalidFrame();

			var count = Read32(0);
			if (count == 0 || count > BatchCapacity)
				HaltInvalidFrame();

			for (var index = 0; index < count; index++)
			{
				payloadOffset = index * PayloadSize;
				ReceiveFrame(false);
				Validate();
				batchIds[index] = id;
				batchLengths[index] = length;
			}

			for (var index = 0; index < count; index++)
			{
				payloadOffset = index * PayloadSize;
				id = batchIds[index];
				length = batchLengths[index];
				TerminationObserver.BeginTest(id, serial);
				var result = Invoke();
				Send32(id);
				Send32((uint)result);
				Send32((uint)(result >> 32));
				TerminationObserver.EndTest();
			}
		}
	}

	private static void ReceiveFrame(bool announce)
	{
		id = 0;
		length = 0;
		var used = 0;
		var idle = 0;
		while (true)
		{
			if ((serial.Load32(0x18) & 0x10) != 0)
			{
				if (announce && ++idle == 1000000)
				{
					SendReady();
					idle = 0;
				}
				continue;
			}

			var value = (byte)serial.Load32();
			if (used < 4)
				id |= (uint)value << (used * 8);
			else if (used == 4)
			{
				length = value;
				if (length > PayloadSize)
					HaltInvalidFrame();
			}
			else
				payload[payloadOffset + used - 5] = value;

			used++;
			if (used == length + 5)
				return;
		}
	}

	private static void Validate()
	{
		if (id == 0 || length < HeaderSize || length > PayloadSize || (length - HeaderSize) % 8 != 0
			|| Read64(0) == 0 || Read32(8) > 4 || Read32(12) != (uint)(length - HeaderSize) / 4)
			HaltInvalidFrame();
	}

	private static ulong Invoke()
	{
		var address = Read64(0);
		var a = Parameter(0);
		var b = Parameter(1);
		var c = Parameter(2);
		var d = Parameter(3);
		var e = Parameter(4);

		switch (Read32(8))
		{
			case 0:
				CallVoid(address, a, b, c, d, e);
				return 0;
			case 1:
				return Call32(address, a, b, c, d, e);
			case 2:
				return Call64(address, a, b, c, d, e);
			case 3:
				return new FloatingPointBits { Double = CallR8(address, a, b, c, d, e) }.Wide;
			case 4:
				return new FloatingPointBits { Single = CallR4(address, a, b, c, d, e) }.Word;
			default:
				HaltInvalidFrame();
				return 0;
		}
	}

	private static ulong Parameter(int index)
	{
		var offset = HeaderSize + index * 8;
		return length >= offset + 8 ? Read64(offset) : 0;
	}

	private static uint Read32(int offset)
	{
		offset += payloadOffset;
		return (uint)(payload[offset] | payload[offset + 1] << 8 | payload[offset + 2] << 16 | payload[offset + 3] << 24);
	}

	private static ulong Read64(int offset) => Read32(offset) | ((ulong)Read32(offset + 4) << 32);

	private static void SendReady()
	{
		Send32(0);
		Send32(0x4E554F4D);
		Send32(0x34365449);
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
		while ((serial.Load32(0x18) & 0x20) != 0) { }
		serial.Store32(value);
	}

	public static void WriteError(Pointer uart, string message)
	{
		for (var index = 0; index < message.Length; index++)
		{
			while ((uart.Load32(0x18) & 0x20) != 0) { }
			uart.Store32((byte)message[index]);
		}
	}

	private static void HaltInvalidFrame()
	{
		WriteError(serial, "ARM64 unit tests: invalid frame\r\n");
		while (true) { }
	}
}
