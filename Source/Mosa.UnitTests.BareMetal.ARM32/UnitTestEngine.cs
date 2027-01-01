// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using Mosa.Kernel.BareMetal.ARM32;

namespace Mosa.UnitTests.BareMetal.ARM32;

public static class UnitTestEngine
{
	[StructLayout(LayoutKind.Explicit)]
	private struct FloatingPointBits
	{
		[FieldOffset(0)] public float Single;
		[FieldOffset(0)] public double Double;
		[FieldOffset(0)] public uint Low;
		[FieldOffset(0)] public ulong Wide;
	}

	// Must match the host UnitTestEngine's maximum send batch.
	private const int BatchCapacity = 1000;
	private const int PayloadSize = 52;
	private static readonly byte[] payload = new byte[BatchCapacity * PayloadSize];
	private static readonly uint[] batchIds = new uint[BatchCapacity];
	private static readonly int[] batchLengths = new int[BatchCapacity];
	private static int payloadOffset;

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::UnitTestCall")]
	private static extern uint Call32(uint address, uint a, uint b, uint c, uint d, uint e, uint f, uint g, uint h, uint i, uint j);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::UnitTestCall")]
	private static extern ulong Call64(uint address, uint a, uint b, uint c, uint d, uint e, uint f, uint g, uint h, uint i, uint j);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::UnitTestCall")]
	private static extern float CallR4(uint address, uint a, uint b, uint c, uint d, uint e, uint f, uint g, uint h, uint i, uint j);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::UnitTestCall")]
	private static extern double CallR8(uint address, uint a, uint b, uint c, uint d, uint e, uint f, uint g, uint h, uint i, uint j);

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::UnitTestCall")]
	private static extern void CallVoid(uint address, uint a, uint b, uint c, uint d, uint e, uint f, uint g, uint h, uint i, uint j);

	private static uint id;
	private static int length;

	public static void Run()
	{
		SendReady();
		ReceiveFrame(true);
		if (id != 0 || length != 0)
			Halt();

		while (true)
		{
			payloadOffset = 0;
			ReceiveFrame(false);
			if (id != 0 || length != 4)
				Halt();
			var count = Read32(0);
			if (count == 0 || count > BatchCapacity)
				Halt();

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
				Execute();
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
			if (!SerialController.IsDataReady())
			{
				if (announce && ++idle == 1000000)
				{
					SendReady();
					idle = 0;
				}
				continue;
			}
			var value = SerialController.Read();
			if (used < 4)
				id |= (uint)value << (used * 8);
			else if (used == 4)
			{
				length = value;
				if (length > PayloadSize)
					Halt();
			}
			else
				payload[payloadOffset + used - 5] = value;
			used++;
			if (used == length + 5)
				return;
		}
	}

	private static void Execute()
	{
		Validate();
		TerminationObserver.BeginTest(id);
		var result = Invoke();
		Send32(id);
		Send32((uint)result);
		Send32((uint)(result >> 32));
		TerminationObserver.EndTest();
	}

	private static void Validate()
	{
		if (id == 0 || length < 12 || length > 52 || (length - 12) % 4 != 0
			|| Read32(0) == 0 || Read32(4) > 4 || Read32(8) != (uint)(length - 12) / 4)
			Halt();
	}

	private static ulong Invoke()
	{
		var address = Read32(0);
		switch (Read32(4))
		{
			case 0:
				CallVoid(address, Parameter(0), Parameter(1), Parameter(2), Parameter(3), Parameter(4), Parameter(5), Parameter(6), Parameter(7), Parameter(8), Parameter(9));
				return 0;
			case 2:
				return Call64(address, Parameter(0), Parameter(1), Parameter(2), Parameter(3), Parameter(4), Parameter(5), Parameter(6), Parameter(7), Parameter(8), Parameter(9));
			case 3:
				return new FloatingPointBits { Double = CallR8(address, Parameter(0), Parameter(1), Parameter(2), Parameter(3), Parameter(4), Parameter(5), Parameter(6), Parameter(7), Parameter(8), Parameter(9)) }.Wide;
			case 4:
				return new FloatingPointBits { Single = CallR4(address, Parameter(0), Parameter(1), Parameter(2), Parameter(3), Parameter(4), Parameter(5), Parameter(6), Parameter(7), Parameter(8), Parameter(9)) }.Low;
			default:
				return Call32(address, Parameter(0), Parameter(1), Parameter(2), Parameter(3), Parameter(4), Parameter(5), Parameter(6), Parameter(7), Parameter(8), Parameter(9));
		}
	}

	private static uint Parameter(int index)
	{
		var offset = 12 + index * 4;
		return length >= offset + 4 ? Read32(offset) : 0;
	}

	private static void Halt()
	{
		while (true) { }
	}

	private static uint Read32(int offset)
	{
		offset += payloadOffset;
		return (uint)(payload[offset] | payload[offset + 1] << 8 | payload[offset + 2] << 16 | payload[offset + 3] << 24);
	}

	// Reuse the synchronized polling-guest handshake used by the x64 runner.
	private static void SendReady()
	{
		Send32(0);
		Send32(0x4E554F4D);
		Send32(0x34365449);
	}

	private static void Send32(uint value)
	{
		SerialController.Write((byte)value);
		SerialController.Write((byte)(value >> 8));
		SerialController.Write((byte)(value >> 16));
		SerialController.Write((byte)(value >> 24));
	}

}
