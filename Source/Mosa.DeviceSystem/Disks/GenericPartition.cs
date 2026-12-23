// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Disks;

/// <summary>
/// Describes a discovered MBR or GPT partition of a disk.
/// </summary>
public class GenericPartition
{
	public GenericPartition(uint index) => Index = index;

	public bool Bootable { get; set; }

	public bool ReadOnly { get; set; }

	public uint Index { get; private set; }

	public ulong StartLBA { get; set; }

	public ulong EndLBA => StartLBA + TotalBlocks;

	public ulong TotalBlocks { get; set; }

	public byte PartitionType { get; set; }

	public uint[] GUID { get; set; }
}
