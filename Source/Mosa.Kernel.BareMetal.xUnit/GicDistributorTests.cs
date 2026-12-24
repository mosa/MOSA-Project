// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.ARM64;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Runtime.ARM64
{
	internal static class Native
	{
		internal static void Dsb() { }
		internal static void Yield() { }
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class GicDistributorTests
	{
		[Theory]
		[InlineData(0u, 32u)]
		[InlineData(1u, 64u)]
		[InlineData(31u, 1020u)]
		public void EnablesAffinityRoutingBeforeConfiguringAllSpis(uint typer, uint count)
		{
			const uint baseAddress = 0x1000;
			const ulong affinity = 0x1200345678;
			Pointer.Memory = new byte[0x10000];
			var distributor = new Pointer(baseAddress);
			distributor.Store32(0, 3);
			distributor.Store32(4, typer);
			var writes = new List<(ulong Address, ulong Value, int Size)>();
			Pointer.ObserveWrite = (address, value, size) => writes.Add((address, value, size));
			try
			{
				Assert.True(GicDistributor.Initialize(distributor, affinity));
			}
			finally
			{
				Pointer.ObserveWrite = null;
			}

			Assert.Equal((baseAddress, 0ul, 4), writes[0]);
			Assert.Equal((baseAddress, 0x10ul, 4), writes[1]);
			Assert.Equal((baseAddress, 0x12ul, 4), writes[^1]);
			Assert.Equal((int)((count + 31) / 32 - 1), writes.Count(write => write.Size == 4 && write.Address >= baseAddress + 0x84 && write.Address < baseAddress + 0x100));
			for (var interrupt = 32u; interrupt < count; interrupt++)
			{
				Assert.Contains((baseAddress + 0x400ul + interrupt, 0xA0ul, 1), writes);
				Assert.Contains((baseAddress + 0x6000ul + interrupt * 8, affinity, 8), writes);
			}
			Assert.DoesNotContain(writes, write => write.Address == baseAddress + 0x400ul + count);
		}
	}
}
