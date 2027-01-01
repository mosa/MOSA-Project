// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.x64;
using Mosa.Runtime;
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
		var idtPages = InitializeHeap(request);
		Mosa.Runtime.StartUp.InitializeAssembly();
		Mosa.Runtime.StartUp.InitializeRuntimeMetadata();
		IDT.Setup(new Pointer(idtPages), new Pointer(idtPages + 4096));
		UnitTestEngine.Run();
	}

	private static ulong InitializeHeap(ulong request)
	{
		const ulong heapSize = 64 * 1024 * 1024;
		const ulong idtSize = 8192;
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
			if (length < heapSize + idtSize || virtualAddress < offset || virtualAddress + heapSize + idtSize < virtualAddress || (virtualAddress & 4095) != 0)
				continue;

			InitialGCMemory.Initialize(new AddressRange(virtualAddress + idtSize, heapSize));
			return virtualAddress;
		}

		Halt();
		return 0;
	}

	private static ulong Read64(ulong address) => Native.Get32(address) | ((ulong)Native.Get32(address + 4) << 32);

	[DoesNotReturn]
	private static void Halt()
	{
		while (true)
			Native.Hlt();
	}
}
