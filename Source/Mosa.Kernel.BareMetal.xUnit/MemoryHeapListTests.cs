// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.VirtualMemory;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class MemoryHeapListTests
{
	[Fact]
	public void AdjacentHeapEntriesDoNotOverlap()
	{
		Pointer.Memory = new byte[8192];
		var table = new MemoryHeapList(new Pointer(4096));
		var first = table.GetHeapEntry(0);
		var second = table.GetHeapEntry(1);
		table.Count = 2;
		first.Address = new Pointer(0x10000);
		first.Size = 0x2000;
		first.Used = 0x1234;
		second.Address = new Pointer(0x20000);
		second.Size = 0x3000;
		second.Used = 0x567;

		Assert.Equal(2u, table.Count);
		Assert.Equal(0x10000u, first.Address.ToUInt32());
		Assert.Equal(0x2000u, first.Size);
		Assert.Equal(0x1234u, first.Used);
		Assert.Equal(0x20000u, second.Address.ToUInt32());
		Assert.Equal(0x3000u, second.Size);
		Assert.Equal(0x567u, second.Used);
	}

	[Fact]
	public void LastEntryFitsInMetadataPage()
	{
		Pointer.Memory = new byte[8196];
		var table = new MemoryHeapList(new Pointer(4096));
		var last = table.GetHeapEntry(MemoryHeapList.MaximumHeaps - 1);
		last.Address = new Pointer(0x1234);
		last.Size = 0x2000;
		last.Used = 0x1000;

		Assert.Equal(341u, MemoryHeapList.MaximumHeaps);
		Assert.Equal(0x1234u, last.Address.ToUInt32());
		Assert.Equal(0x2000u, last.Size);
		Assert.Equal(0x1000u, last.Used);
		Assert.Equal(0u, new Pointer(8192).Load32());
	}
}
