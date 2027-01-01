// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Page Table
/// </summary>
public static class PageTable
{
	public static void Setup()
	{
		Debug.WriteLineM1("D", "memory", "page_table.setup.begin");

		Platform.PageTable.Setup();
		Platform.PageTable.Initialize();

		//// Unmap the first page for null pointer exceptions
		//MapVirtualAddressToPhysical(Pointer.Zero, Pointer.Zero, false);

		Platform.PageTable.Enable();

		Debug.WriteLineM1("I", "memory", "page_table.setup.complete");
	}

	/// <summary>
	/// Maps the virtual address to physical.
	/// </summary>
	/// <param name="virtualAddress">The virtual address.</param>
	/// <param name="physicalAddress">The physical address.</param>
	public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true)
	{
		Platform.PageTable.MapVirtualAddressToPhysical(virtualAddress, physicalAddress, present);
	}

	public static bool SetPageAccessible(Pointer virtualAddress, bool accessible)
		=> Platform.PageTable.SetPageAccessible(virtualAddress, accessible);

	// The snapshot can become stale as soon as this method returns; it cannot authorize a frame release.
	public static bool TryGetPhysicalAliases(Pointer physicalAddress, ulong[] addresses, out int count)
		=> Platform.PageTable.TryGetPhysicalAliases(physicalAddress, addresses, out count);

	/// <summary>
	/// Gets the physical memory.
	/// </summary>
	/// <param name="virtualAddress">The virtual address.</param>
	/// <returns></returns>
	public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress)
	{
		return Platform.PageTable.GetPhysicalAddressFromVirtual(virtualAddress);
	}
}
