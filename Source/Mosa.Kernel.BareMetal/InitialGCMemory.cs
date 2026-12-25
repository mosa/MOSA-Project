// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public static class InitialGCMemory
{
	private static Pointer Available;
	private static Pointer End;
	private static IInitialGCMemoryProvider provider;

	public static void Initialize()
	{
		Initialize(Platform.GetInitialGCMemoryPool());
	}

	public static void Initialize(AddressRange region)
	{
		Debug.WriteLineM1("D", "memory", "initial_gc.setup.begin");

		var startAddress = region.Address.ToUInt64();
		var maximumAddress = Pointer.Size == 4 ? uint.MaxValue : ulong.MaxValue;

		if (region.Size == 0 || region.Size > uint.MaxValue || startAddress > maximumAddress || region.Size > maximumAddress - startAddress)
			Debug.Fatal();

		Available = Platform.GetVirtualAddressFromPhysical(region.Address);
		var virtualStart = Available.ToUInt64();
		if (region.Size > maximumAddress - virtualStart)
			Debug.Fatal();
		End = new Pointer(virtualStart + region.Size);

		BootStatus.IsGCEnabled = false;

		Debug.WriteLineM1("I", "memory", "initial_gc.setup.complete");
	}

	/// <summary>
	/// Installs an optional shared-arena provider. The provider must be fully
	/// initialized before publication and must not call back into InitialGCMemory.
	/// </summary>
	public static void SetProvider(IInitialGCMemoryProvider value)
	{
		provider = value;
		if (value != null)
			BootStatus.IsGCEnabled = false;
	}

	public static Pointer AllocateMemory(uint size)
	{
		var currentProvider = provider;
		if (currentProvider != null)
			return currentProvider.AllocateManaged(size);

		//Debug.WriteLine("+ Initial Allocation Object: size = ", size, " @ ", new Hex(Available));

		var available = Available;
		if (available > End || size > End.ToUInt64() - available.ToUInt64())
			Debug.Fatal();

		Available += size;

		Internal.MemoryClear(available, size);

		return available;
	}
}
