// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.RISCV64;
using Xunit;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class InitialLayoutTests
{
	[Fact]
	public void QemuVirtRanges_AreAlignedDisjointAndCoverRam()
	{
		const ulong initialGCAddress = InitialLayout.KernelReservedEnd;
		const ulong availableAddress = initialGCAddress + InitialLayout.InitialGCSize;
		var ranges = new[]
		{
			(Start: InitialLayout.RamAddress, End: InitialLayout.KernelReservedEnd, Name: "kernel/firmware"),
			(Start: initialGCAddress, End: availableAddress, Name: "initial GC"),
			(Start: availableAddress, End: InitialLayout.BootReservedAddress, Name: "available"),
			(Start: InitialLayout.BootReservedAddress, End: InitialLayout.RamEnd, Name: "boot stack"),
		};

		Assert.Equal(InitialLayout.RamAddress + InitialLayout.RamSize, InitialLayout.RamEnd);
		Assert.Equal(InitialLayout.RamEnd, InitialLayout.InitialStackAddress);
		for (var index = 0; index < ranges.Length; index++)
		{
			var range = ranges[index];
			Assert.True(range.Start < range.End, range.Name);
			Assert.True((range.Start & 0xFFFUL) == 0, range.Name);
			Assert.True((range.End & 0xFFFUL) == 0, range.Name);
			if (index != 0)
				Assert.Equal(ranges[index - 1].End, range.Start);
		}

		Assert.Equal(InitialLayout.RamEnd, ranges[^1].End);
	}
}
