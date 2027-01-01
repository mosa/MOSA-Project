// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;

namespace Mosa.Runtime.RISCV64;

/// <summary>
/// Provides the small initial heap required while the minimal runtime is starting.
/// The storage is reserved by the RISC-V linker as BSS; this is not a garbage collector.
/// </summary>
[NoSafePoint]
[NoManagedAllocation]
public static class InitialMemory
{
	private const uint HeapSize = InitialLayout.HeapSize;
	private const uint Alignment = InitialLayout.HeapAlignment;
	private static Pointer available;
	private static Pointer end;
	private static int allocatorLock;
	private static bool initialized;

	[Plug("Mosa.Runtime.GC::AllocateMemory")]
	private static Pointer AllocateMemory(uint size)
	{
		while (Native.AtomicCompareExchange32(ref allocatorLock, 1, 0) != 0)
			Native.Nop();

		try
		{
			if (!initialized)
			{
				available = Native.GetInitialHeap();
				end = available + HeapSize;
				initialized = true;
			}

			if (size > uint.MaxValue - (Alignment - 1))
				FailOutOfMemory();
			var alignedSize = (size + Alignment - 1) & ~(Alignment - 1);
			var current = available;
			if (current.IsNull || current > end || alignedSize > end.ToUInt64() - current.ToUInt64())
				FailOutOfMemory();

			available = current + alignedSize;
			for (var offset = 0u; offset < alignedSize; offset += 8)
				current.Store64(offset, 0);

			return current;
		}
		finally
		{
			Native.AtomicCompareExchange32(ref allocatorLock, 0, 1);
		}
	}

	private static void FailOutOfMemory()
	{
		Native.FatalBreak();
		while (true)
			Native.Nop();
	}
}
