// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public static class InitialGCMemory
{
	private static Pointer Available;
	private static Pointer End;

	public static void Initialize()
	{
		Debug.WriteLine("InitialGCMemory:Setup()\n");

		var region = Platform.GetInitialGCMemoryPool();
		var startAddress = region.Address.ToUInt64();
		var maximumAddress = Pointer.Size == 4 ? uint.MaxValue : ulong.MaxValue;
		if (region.Size == 0 || region.Size > uint.MaxValue || startAddress > maximumAddress || region.Size > maximumAddress - startAddress)
			Debug.Fatal();

		End = new Pointer(startAddress + region.Size);
		Internal.MemoryClear(region.Address, (uint)region.Size);

		Available = region.Address;

		BootStatus.IsGCEnabled = false;

		Debug.WriteLine("InitialGCMemory:Setup() [Exit]\n");
	}

	public static Pointer AllocateMemory(uint size)
	{
		//Debug.WriteLine("+ Initial Allocation Object: size = ", size, " @ ", new Hex(Available));

		var available = Available;
		if (available > End || size > End.ToUInt64() - available.ToUInt64())
			Debug.Fatal();

		Available += size;

		Internal.MemoryClear(available, size);

		return available;
	}
}
