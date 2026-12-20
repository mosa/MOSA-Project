// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.x64;
using Mosa.Runtime.x64;

namespace Mosa.UnitTests.BareMetal.x64;

public static class Boot
{
	[DoesNotReturn]
	public static void Main() => Initialize(0);

	[DoesNotReturn]
	public static void LimineInitialize(ulong request) => Initialize(request);

	[DoesNotReturn]
	public static void Initialize(ulong request)
	{
		SSE.Setup();
		InitializeHeap(request);
		Mosa.Runtime.StartUp.InitializeAssembly();
		Mosa.Runtime.StartUp.InitializeRuntimeMetadata();
		UnitTestEngine.Run();
	}

	private static void InitializeHeap(ulong request)
	{
		const ulong heapSize = 64 * 1024 * 1024;
		var memoryMap = Read64(request + 88);
		var directMap = Read64(request + 136);
		if (memoryMap == 0 || directMap == 0)
			Halt();

		var count = Read64(memoryMap + 8);
		var entries = Read64(memoryMap + 16);
		var offset = Read64(directMap + 8);
		if (entries == 0 || offset == 0)
			Halt();

		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0 || Read64(entry + 16) != 0)
				continue;

			var address = Read64(entry);
			var length = Read64(entry + 8);
			var virtualAddress = address + offset;
			if (length < heapSize || virtualAddress < offset || virtualAddress + heapSize < virtualAddress)
				continue;

			InitialGCMemory.Initialize(new AddressRange(virtualAddress, heapSize));
			return;
		}

		Halt();
	}

	private static ulong Read64(ulong address) => Native.Get32(address) | ((ulong)Native.Get32(address + 4) << 32);

	[DoesNotReturn]
	private static void Halt()
	{
		while (true)
			Native.Hlt();
	}
}
