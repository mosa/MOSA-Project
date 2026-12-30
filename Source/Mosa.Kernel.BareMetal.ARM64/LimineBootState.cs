// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM64;

[NoSafePoint]
public static class LimineBootState
{
	private static ulong bootAddress;
	private static ulong bootSize;
	private static ulong heapAddress;
	private static ulong heapSize;
	private static ulong directMapOffset;
	private static ulong memoryMapResponse;

	internal static ulong BootAddress => bootAddress;

	internal static ulong BootSize => bootSize;

	internal static ulong HeapAddress => heapAddress;

	internal static ulong HeapSize => heapSize;

	internal static ulong MemoryMapResponse => memoryMapResponse;

	public static bool TryInitialize(ulong request, ulong reserveSize, ulong initialHeapSize)
	{
		if (directMapOffset != 0 || reserveSize == 0 || initialHeapSize == 0 ||
			(reserveSize & 4095) != 0 || (initialHeapSize & 4095) != 0 ||
			initialHeapSize > uint.MaxValue || reserveSize > ulong.MaxValue - initialHeapSize)
			return false;

		if (!LimineBootMemory.TrySelect(request, reserveSize + initialHeapSize, out var address, out var offset))
			return false;

		bootAddress = address;
		bootSize = reserveSize;
		heapAddress = address + reserveSize;
		heapSize = initialHeapSize;
		memoryMapResponse = new Pointer(request).Load64(88);
		directMapOffset = offset;
		return true;
	}

	internal static bool TryTranslate(ulong physical, out ulong virtualAddress)
	{
		virtualAddress = 0;
		if (directMapOffset == 0 || physical > ulong.MaxValue - directMapOffset)
			return false;

		virtualAddress = physical + directMapOffset;
		return true;
	}
}
