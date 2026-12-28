// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public class FixedMemorySetTests
{
	[Theory]
	[InlineData(4)]
	[InlineData(8)]
	[InlineData(12)]
	[InlineData(16)]
	[InlineData(24)]
	[InlineData(32)]
	[InlineData(48)]
	[InlineData(64)]
	public void FixedSetMatchesSizeAndPreservesBoundaryBytes(int size)
	{
		const ulong start = 0x100;
		const byte value = 0x5A;

		for (var index = 0u; index < 96u; index++)
			HostMemory.Write8(start + index, (byte)(0xA0 + index));

		var destination = new Pointer(start + 16);
		switch (size)
		{
			case 4:
				Internal.MemorySet_4(destination, value);
				break;
			case 8:
				Internal.MemorySet_8(destination, value);
				break;
			case 12:
				Internal.MemorySet_12(destination, value);
				break;
			case 16:
				Internal.MemorySet_16(destination, value);
				break;
			case 24:
				Internal.MemorySet_24(destination, value);
				break;
			case 32:
				Internal.MemorySet_32(destination, value);
				break;
			case 48:
				Internal.MemorySet_48(destination, value);
				break;
			case 64:
				Internal.MemorySet_64(destination, value);
				break;
		}

		for (var index = 0u; index < 96u; index++)
		{
			var address = start + index;
			var expected = address >= start + 16 && address - (start + 16) < (uint)size
				? value
				: (byte)(0xA0 + index);
			Assert.Equal(expected, HostMemory.Read8(address));
		}
	}
}
