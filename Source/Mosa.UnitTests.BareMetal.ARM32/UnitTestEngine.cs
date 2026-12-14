// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using Mosa.Kernel.BareMetal.ARM32;

namespace Mosa.UnitTests.BareMetal.ARM32;

public static class UnitTestEngine
{
	private static readonly byte[] payload = new byte[255];

	[DllImport("Mosa.Compiler.ARM32.Intrinsic::UnitTestCall")]
	private static extern uint Call(uint address, uint a, uint b, uint c, uint d);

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
			ReceiveFrame(false);
			if (id != 0 || length != 4 || Read32(0) != 1)
				Halt();
			ReceiveFrame(false);
			Execute();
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
				length = value;
			else
				payload[used - 5] = value;
			used++;
			if (used == length + 5)
				return;
		}
	}

	private static void Execute()
	{
		Validate();
		var result = Invoke();
		Send32(id);
		Send32(result);
		Send32(0);
	}

	private static void Validate()
	{
		if (id == 0 || length < 12 || length > 28 || (length - 12) % 4 != 0
			|| Read32(0) == 0 || Read32(4) != 1 || Read32(8) != (uint)(length - 12) / 4)
			Halt();
	}

	private static uint Invoke()
	{
		return Call(Read32(0), Parameter(0), Parameter(1), Parameter(2), Parameter(3));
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

	private static uint Read32(int offset) => (uint)(payload[offset] | payload[offset + 1] << 8 | payload[offset + 2] << 16 | payload[offset + 3] << 24);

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
