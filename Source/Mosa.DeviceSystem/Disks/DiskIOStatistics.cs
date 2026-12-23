// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.Disks;

/// <summary>A point-in-time snapshot of requests made through a disk device.</summary>
public struct DiskIOStatistics
{
	public ulong ReadOperations { get; internal set; }
	public ulong WriteOperations { get; internal set; }
	public ulong ReadBlocks { get; internal set; }
	public ulong WrittenBlocks { get; internal set; }
	public ulong ReadBytes { get; internal set; }
	public ulong WrittenBytes { get; internal set; }
	public ulong FailedReads { get; internal set; }
	public ulong FailedWrites { get; internal set; }
}

/// <summary>Provides a consistent snapshot of a disk device's I/O counters.</summary>
public interface IDiskIOStatistics
{
	DiskIOStatistics GetIOStatistics();
}
