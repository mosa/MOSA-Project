// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.ARM64;
using Mosa.Runtime;

namespace Mosa.UnitTests.BareMetal.ARM64;

public static class Boot
{
	public static void Main() => Halt();

	public static void ForceInclude() => PlatformPlug.ForceInclude();

	public static void LimineInitialize(ulong request)
	{
		var memoryMap = new Pointer(request).Load64(88);
		var directMap = new Pointer(request).Load64(136);
		if (memoryMap == 0 || directMap == 0)
			Halt();

		var offset = new Pointer(directMap).Load64(8);
		if (offset == 0 || offset > ulong.MaxValue - 0x09000000UL)
			Halt();

		var serial = new Pointer(offset + 0x09000000UL);
		if (!InitializeHeap(memoryMap, offset))
		{
			UnitTestEngine.WriteError(serial, "ARM64 unit tests: no suitable initial heap\r\n");
			Halt();
		}

		StartUp.InitializeAssembly();
		StartUp.InitializeRuntimeMetadata();
		UnitTestEngine.Run(serial);
	}

	private static bool InitializeHeap(ulong response, ulong offset)
	{
		const uint heapSize = 64 * 1024 * 1024;
		var map = new Pointer(response);
		var count = map.Load64(8);
		var entries = map.Load64(16);
		if (count == 0 || count > 4096 || entries == 0 || entries > ulong.MaxValue - count * 8)
			return false;

		for (var index = 0UL; index < count; index++)
		{
			var entryAddress = new Pointer(entries + index * 8).Load64();
			if (entryAddress == 0)
				return false;

			var entry = new Pointer(entryAddress);
			var address = entry.Load64();
			var length = entry.Load64(8);
			if (entry.Load64(16) != 0 || length < heapSize || (address & 4095) != 0
				|| address > ulong.MaxValue - length || address > ulong.MaxValue - offset
				|| heapSize > ulong.MaxValue - (address + offset))
				continue;

			InitialGCMemory.Initialize(new AddressRange(address + offset, heapSize));
			return true;
		}

		return false;
	}

	private static void Halt()
	{
		while (true) { }
	}
}
