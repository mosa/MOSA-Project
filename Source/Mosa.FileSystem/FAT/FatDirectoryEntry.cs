// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.FileSystem.FAT;

/// <summary>A read-only snapshot of a FAT short-name directory entry.</summary>
public sealed class FatDirectoryEntry
{
	public string Name { get; }
	public uint Size { get; }
	public FatFileAttributes Attributes { get; }
	public uint FirstCluster { get; }
	public bool IsDirectory => (Attributes & FatFileAttributes.SubDirectory) != 0;

	internal FatDirectoryEntry(string name, uint size, FatFileAttributes attributes, uint firstCluster)
	{
		Name = name;
		Size = size;
		Attributes = attributes;
		FirstCluster = firstCluster;
	}
}
