// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// The concrete layout of an image, resolved by the specification
/// handler (or the default handler): real values only — no relative
/// sizes, no defaults left open (integration step T3).
/// </summary>
public sealed class ImageLayout
{
	public string DiskType;              // "mbr" | "gpt"
	public string Platform;
	public long DiskSize;                // bytes, resolved
	public byte[] BootCode;              // null = all zeros
	public IReadOnlyList<PartitionLayout> Partitions;
}

public sealed class PartitionLayout
{
	public int Index;                    // 0-3; the partition's identity
	public string Name;                  // partition-name-{index}; the GPT partition name, descriptive only
	public long Size;                    // bytes, resolved (FAT32 minimum applied)
	public long Offset;                  // bytes, resolved
	public string Type;                  // friendly name or raw GUID / hex byte
	public string FileSystem;            // "fat32" in v1
	public string Label;                 // truncated to 11 characters
	public bool Bootable;
}

/// <summary>
/// The FAT attribute set, as named by the attribute command
/// (read-only, hidden, system, archive).
/// </summary>
[Flags]
public enum FatAttributes
{ None = 0, ReadOnly = 1, Hidden = 2, System = 4, Archive = 8 }

/// <summary>
/// A file whose placement in the image has been resolved: where it
/// lands, the payload, and its attributes.
/// </summary>
public sealed record ResolvedFile(string TargetPath, VirtualFile File, FatAttributes Attributes);
