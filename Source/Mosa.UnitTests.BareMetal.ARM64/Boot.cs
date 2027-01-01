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
		if (!InitializeHeap(request))
		{
			UnitTestEngine.WriteError(serial, "ARM64 unit tests: no suitable initial heap\r\n");
			Halt();
		}

		StartUp.InitializeAssembly();
		StartUp.InitializeRuntimeMetadata();
		UnitTestEngine.Run(serial);
	}

	private static bool InitializeHeap(ulong request)
	{
		const uint bootReserveSize = 64 * 1024;
		const uint heapSize = 64 * 1024 * 1024;
		if (!LimineBootState.TryInitialize(request, bootReserveSize, heapSize))
			return false;

		InitialGCMemory.Initialize();
		return true;
	}

	private static void Halt()
	{
		while (true) { }
	}
}
