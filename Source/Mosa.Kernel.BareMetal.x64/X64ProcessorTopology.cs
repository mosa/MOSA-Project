// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

internal struct X64ProcessorTopologyDecoder
{
	private uint smtShift;
	private uint packageShift;
	private uint logicalPerCore;
	private bool hasSmtLevel;
	private bool hasCoreLevel;
	private bool hasLevel;

	internal bool AddLevel(uint levelType, uint shift, uint logicalCount)
	{
		if (levelType is < 1 or > 5 || shift > 31 || logicalCount == 0 ||
			logicalCount > (1u << (int)shift) || (hasLevel && shift < packageShift))
			return false;
		hasLevel = true;
		packageShift = shift;
		if (levelType == 1)
		{
			if (hasSmtLevel)
				return false;
			smtShift = shift;
			logicalPerCore = logicalCount;
			hasSmtLevel = true;
		}
		else if (levelType == 2)
		{
			if (hasCoreLevel || (hasSmtLevel &&
				(logicalCount < logicalPerCore || logicalCount % logicalPerCore != 0)))
				return false;
			hasCoreLevel = true;
		}
		return true;
	}

	internal bool TryGetTopology(uint apicId, out uint packageId, out uint coreId,
		out uint siblingGroup, out uint siblingIndex, out uint placementRank, out uint threadsPerCore)
	{
		packageId = coreId = siblingGroup = siblingIndex = placementRank = threadsPerCore = 0;
		if (!hasCoreLevel || packageShift < smtShift)
			return false;
		var coreBits = packageShift - smtShift;
		var coreMask = coreBits == 32 ? uint.MaxValue : coreBits == 0 ? 0 : (1u << (int)coreBits) - 1;
		var siblingMask = smtShift == 0 ? 0 : (1u << (int)smtShift) - 1;
		packageId = packageShift == 0 ? apicId : apicId >> (int)packageShift;
		coreId = (apicId >> (int)smtShift) & coreMask;
		siblingIndex = apicId & siblingMask;
		siblingGroup = apicId >> (int)smtShift;
		placementRank = siblingIndex;
		threadsPerCore = hasSmtLevel ? logicalPerCore : 1u;
		return true;
	}
}

internal static class X64ProcessorTopology
{
	private const uint TopologyLeafV2 = 0x1F;
	private const uint TopologyLeaf = 0x0B;
	private const uint CacheLeaf = 4;
	private const uint CoreTypeLeaf = 0x1A;

	internal static ProcessorTopologyInfo ReadCurrentProcessor(int slot, uint expectedApicId)
	{
		var maxLeaf = (uint)Native.CpuIdRAX(0, 0);
		var topology = new X64ProcessorTopologyDecoder();
		var topologyValid = false;
		if (maxLeaf >= TopologyLeafV2)
			topologyValid = TryReadTopology(TopologyLeafV2, expectedApicId, ref topology);
		if (!topologyValid && maxLeaf >= TopologyLeaf)
		{
			topology = default;
			topologyValid = TryReadTopology(TopologyLeaf, expectedApicId, ref topology);
		}

		uint packageId;
		uint coreId;
		uint siblingGroup;
		uint siblingIndex;
		uint placementRank;
		uint threadsPerCore;
		if (!topologyValid || !topology.TryGetTopology(expectedApicId, out packageId, out coreId,
			out siblingGroup, out siblingIndex, out placementRank, out threadsPerCore))
		{
			var unknown = ProcessorTopologyInfo.CreateUnknown(slot, expectedApicId);
			packageId = unknown.PackageId;
			coreId = unknown.CoreId;
			siblingGroup = unknown.SiblingGroup;
			siblingIndex = unknown.SiblingIndex;
			placementRank = unknown.PlacementRank;
			threadsPerCore = 1;
		}

		var coreType = maxLeaf >= CoreTypeLeaf ? (byte)(Native.CpuIdRAX(CoreTypeLeaf, 0) >> 24) : ProcessorTopologyInfo.UnknownCoreType;
		if (coreType == 0)
			coreType = ProcessorTopologyInfo.UnknownCoreType;
		ReadPrivateCaches(maxLeaf, threadsPerCore, out var l1Data, out var l1Instruction, out var l2);
		return new ProcessorTopologyInfo(slot, expectedApicId, packageId, coreId, siblingGroup,
			siblingIndex, placementRank, coreType, l1Data, l1Instruction, l2);
	}

	internal static ulong CacheSizeBytes(uint eax, uint ebx, uint ecx)
	{
		if ((eax & 0x1F) == 0)
			return 0;
		var lineSize = (ebx & 0xFFF) + 1UL;
		var partitions = ((ebx >> 12) & 0x3FF) + 1UL;
		var ways = (ebx >> 22) + 1UL;
		var sets = (ulong)ecx + 1;
		if (lineSize > ulong.MaxValue / partitions || lineSize * partitions > ulong.MaxValue / ways ||
			lineSize * partitions * ways > ulong.MaxValue / sets)
			return 0;
		return lineSize * partitions * ways * sets;
	}

	internal static bool IsPrivateCache(uint eax, uint threadsPerCore) =>
		((eax >> 14) & 0xFFF) + 1 <= threadsPerCore;

	private static bool TryReadTopology(uint leaf, uint expectedApicId, ref X64ProcessorTopologyDecoder topology)
	{
		var foundLevel = false;
		for (ulong subleaf = 0; subleaf < 32; subleaf++)
		{
			var eax = (uint)Native.CpuIdRAX(leaf, subleaf);
			var ebx = (uint)Native.CpuIdRBX(leaf, subleaf);
			var ecx = (uint)Native.CpuIdRCX(leaf, subleaf);
			var edx = (uint)Native.CpuIdRDX(leaf, subleaf);
			var levelType = (ecx >> 8) & 0xFF;
			if (levelType == 0 || ebx == 0)
				break;
			if (edx != expectedApicId || !topology.AddLevel(levelType, eax & 0x1F, ebx & 0xFFFF))
				return false;
			foundLevel = true;
		}
		return foundLevel;
	}

	private static void ReadPrivateCaches(uint maxLeaf, uint threadsPerCore,
		out ulong l1Data, out ulong l1Instruction, out ulong l2)
	{
		l1Data = l1Instruction = l2 = ProcessorTopologyInfo.UnknownCacheSize;
		if (maxLeaf < CacheLeaf)
			return;
		for (ulong subleaf = 0; subleaf < 32; subleaf++)
		{
			var eax = (uint)Native.CpuIdRAX(CacheLeaf, subleaf);
			var ebx = (uint)Native.CpuIdRBX(CacheLeaf, subleaf);
			var ecx = (uint)Native.CpuIdRCX(CacheLeaf, subleaf);
			var cacheType = eax & 0x1F;
			if (cacheType == 0)
				return;
			if (!IsPrivateCache(eax, threadsPerCore))
				continue;
			var size = CacheSizeBytes(eax, ebx, ecx);
			if (size == 0)
				continue;
			var level = (eax >> 5) & 7;
			if (level == 1 && (cacheType == 1 || cacheType == 3))
				l1Data = size;
			else if (level == 1 && cacheType == 2)
				l1Instruction = size;
			else if (level == 2 && (cacheType == 1 || cacheType == 3))
				l2 = size;
		}
	}
}
