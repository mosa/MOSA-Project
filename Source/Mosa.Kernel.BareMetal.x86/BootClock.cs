// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>Reads the firmware's 64-bit HPET counter without depending on scheduler ticks.</summary>
internal static class BootClock
{
	internal static Pointer Address { get; private set; }
	private static ulong frequency;
	private static ulong start;

	internal static void Initialize(uint address)
	{
		var registers = new Pointer(address);
		var capabilities = registers.Load32();
		var period = registers.Load32(4);
		if ((capabilities & (1u << 13)) == 0 || period == 0 || period > 100000000)
		{
			Debug.WriteLine("Boot clock: a valid 64-bit HPET is required.");
			return;
		}

		Address = registers;
		frequency = 1000000000000000UL / period;
		registers.Store32(0x10, registers.Load32(0x10) | 1u);
		start = ReadCounter();
		Debug.WriteLine("Boot clock: HPET initialized.");
	}

	internal static bool TryRead(out ulong tenths)
	{
		tenths = 0;
		if (Address.IsNull)
			return false;
		tenths = BareMetal.BootClockMath.ToTenths(unchecked(ReadCounter() - start), frequency);
		return true;
	}

	private static ulong ReadCounter()
	{
		uint high, low;
		do
		{
			high = Address.Load32(0xF4);
			low = Address.Load32(0xF0);
		} while (high != Address.Load32(0xF4));
		return ((ulong)high << 32) | low;
	}
}
