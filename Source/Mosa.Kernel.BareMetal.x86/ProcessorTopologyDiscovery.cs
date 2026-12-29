// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

[NoSafePoint]
internal static class ProcessorTopologyDiscovery
{
	internal static void CaptureCurrentProcessor()
	{
		var apicId = Native.CpuIdEBX(1, 0) >> 24;
		var maxLeaf = Native.CpuIdEAX(0, 0);
		var decoder = new ProcessorTopologyDecoder();
		var valid = maxLeaf >= 0x1F && TryReadTopology(0x1F, apicId, ref decoder) &&
			decoder.TryGetTopology(apicId, out _, out _, out _, out _, out _, out _);

		if (!valid && maxLeaf >= 0x0B)
		{
			decoder = default;
			valid = TryReadTopology(0x0B, apicId, ref decoder);
		}

		if (!valid || !decoder.TryGetTopology(apicId, out var package, out var core,
			out var group, out var sibling, out var rank, out _))
			return;

		ProcessorTopology.SetCurrentTopology(apicId, package, core, group, sibling, rank,
			(decoder.PackageShift << 8) | decoder.SmtShift);
	}

	private static bool TryReadTopology(uint leaf, uint expectedApicId, ref ProcessorTopologyDecoder decoder)
	{
		for (var subleaf = 0u; subleaf < 32; subleaf++)
		{
			var eax = Native.CpuIdEAX(leaf, subleaf);
			var ebx = Native.CpuIdEBX(leaf, subleaf);
			var ecx = Native.CpuIdECX(leaf, subleaf);
			var edx = Native.CpuIdEDX(leaf, subleaf);
			var type = (ecx >> 8) & 0xFF;

			if (type == 0 || (ebx & 0xFFFF) == 0)
				return subleaf != 0;

			if (edx != expectedApicId || !decoder.AddLevel(type, eax & 0x1F, ebx & 0xFFFF))
				return false;
		}

		return false;
	}
}
