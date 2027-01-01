// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.ARM64;

namespace Mosa.Kernel.BareMetal.ARM64;

[NoSafePoint]
internal static class GicDistributor
{
	private const uint PollLimit = 20000000;
	private const uint WritePending = 1u << 31;
	private const uint AffinityRouting = 1u << 4;

	internal static bool Initialize(Pointer distributor, ulong affinity)
	{
		var control = distributor.Load32() & ~3u;
		distributor.Store32(0, control);
		if (!WaitForWrites(distributor))
			return false;

		distributor.Store32(0, control | AffinityRouting);
		if (!WaitForWrites(distributor) || (distributor.Load32() & AffinityRouting) == 0)
			return false;

		var interruptCount = ((distributor.Load32(4) & 0x1F) + 1) * 32;
		if (interruptCount > 1020)
			interruptCount = 1020;

		for (var index = 1u; index < (interruptCount + 31) / 32; index++)
			distributor.Store32(0x80 + index * 4, uint.MaxValue);

		for (var interrupt = 32u; interrupt < interruptCount; interrupt++)
		{
			distributor.Store8(0x400 + interrupt, 0xA0);
			distributor.Store64(0x6000 + interrupt * 8, affinity);
		}

		Native.Dsb();
		distributor.Store32(0, control | AffinityRouting | 2u);
		return WaitForWrites(distributor);
	}

	private static bool WaitForWrites(Pointer distributor)
	{
		Native.Dsb();
		for (var attempt = 0u; attempt < PollLimit; attempt++)
		{
			if ((distributor.Load32() & WritePending) == 0)
				return true;

			Native.Yield();
		}

		return false;
	}
}
