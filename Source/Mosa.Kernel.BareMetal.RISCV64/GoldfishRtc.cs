// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Polling reader for QEMU's Goldfish RTC nanosecond Unix clock.</summary>
internal static class GoldfishRtc
{
	private const uint TimeLow = 0x00;
	private const uint TimeHigh = 0x04;

	internal static bool TryGetTime(out Time time)
	{
		time = default;
		var address = PlatformInventory.RtcAddress;
		if (address == 0 || PlatformInventory.RtcSize < 8 || (address & 3) != 0)
			return false;
		var registers = new Pointer(address);
		// Reading TIME_LOW latches TIME_HIGH. The high register must therefore
		// be read second, and both accesses must remain volatile 32 bits wide.
		Native.DeviceFence();
		var low = Native.MmioLoad32(registers + TimeLow);
		var high = Native.MmioLoad32(registers + TimeHigh);
		var nanoseconds = (ulong)high << 32 | low;
		return GoldfishRtcMath.TryConvert(nanoseconds, out time);
	}
}
