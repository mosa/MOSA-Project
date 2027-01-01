// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

/// <summary>Hardware topology and private-cache data associated with one scheduler slot.</summary>
public readonly struct ProcessorTopologyInfo
{
	public const uint UnknownId = uint.MaxValue;
	public const byte UnknownCoreType = byte.MaxValue;
	public const ulong UnknownCacheSize = ulong.MaxValue;

	public int Slot { get; }

	public uint ApicId { get; }

	public uint PackageId { get; }

	public uint CoreId { get; }

	public uint SiblingGroup { get; }

	public uint SiblingIndex { get; }

	public uint PlacementRank { get; }

	public byte CoreType { get; }

	public ulong L1DataCacheBytes { get; }

	public ulong L1InstructionCacheBytes { get; }

	public ulong L2CacheBytes { get; }

	public ProcessorTopologyInfo(int slot, uint apicId, uint packageId, uint coreId, uint siblingGroup,
		uint siblingIndex, uint placementRank, byte coreType, ulong l1DataCacheBytes,
		ulong l1InstructionCacheBytes, ulong l2CacheBytes)
	{
		Slot = slot;
		ApicId = apicId;
		PackageId = packageId;
		CoreId = coreId;
		SiblingGroup = siblingGroup;
		SiblingIndex = siblingIndex;
		PlacementRank = placementRank;
		CoreType = coreType;
		L1DataCacheBytes = l1DataCacheBytes;
		L1InstructionCacheBytes = l1InstructionCacheBytes;
		L2CacheBytes = l2CacheBytes;
	}

	public static ProcessorTopologyInfo CreateUnknown(int slot, uint apicId) => new(slot, apicId,
		UnknownId, (uint)slot, (uint)slot, 0, 0, UnknownCoreType,
		UnknownCacheSize, UnknownCacheSize, UnknownCacheSize);
}
