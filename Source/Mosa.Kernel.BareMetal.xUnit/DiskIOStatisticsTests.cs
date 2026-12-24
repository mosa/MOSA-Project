// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class DiskIOStatisticsTests
{
	private static DiskDeviceDriver CreateDisk(FakeController controller, uint drive = 0, bool readOnly = false)
	{
		var parent = new Device { Name = "Controller", DeviceDriver = controller };
		var disk = new DiskDeviceDriver { Device = new Device { Parent = parent, Configuration = new DiskDeviceConfiguration { DriveNbr = drive, ReadOnly = readOnly } } };
		disk.Initialize();
		disk.Start();
		Assert.Equal(DeviceStatus.Online, disk.Device.Status);
		return disk;
	}

	[Fact]
	public void RecordsCompletedOperationsByDiskAndSnapshotsAreIndependent()
	{
		var controller = new FakeController();
		var disk = CreateDisk(controller);
		var otherDisk = CreateDisk(controller, 1);
		var before = disk.GetIOStatistics();
		Assert.Equal(8192, disk.ReadBlock(2, 2).Length);
		Assert.True(disk.WriteBlock(4, 3, new byte[12288]));
		Assert.True(disk.ReadBlock(0, 0, Array.Empty<byte>()));
		Assert.True(controller.ReadBlock(0, 0, 1, new byte[4096]));
		var stats = ((IDiskIOStatistics)disk).GetIOStatistics();
		Assert.Equal(0ul, before.ReadOperations);
		Assert.Equal(1ul, stats.ReadOperations);
		Assert.Equal(1ul, stats.WriteOperations);
		Assert.Equal(2ul, stats.ReadBlocks);
		Assert.Equal(3ul, stats.WrittenBlocks);
		Assert.Equal(8192ul, stats.ReadBytes);
		Assert.Equal(12288ul, stats.WrittenBytes);
		Assert.Equal(0ul, stats.FailedReads);
		Assert.Equal(0ul, stats.FailedWrites);
		Assert.Equal(0ul, otherDisk.GetIOStatistics().ReadOperations);
	}

	[Fact]
	public void FailedAndInvalidRequestsDoNotCountAsCompletedTransfers()
	{
		var controller = new FakeController { Succeed = false };
		var disk = CreateDisk(controller);
		Assert.False(disk.ReadBlock(0, 2, new byte[8192]));
		Assert.False(disk.WriteBlock(0, 1, new byte[4096]));
		Assert.False(disk.ReadBlock(100, 1, new byte[4096]));
		Assert.False(disk.WriteBlock(0, 1, new byte[1]));
		Assert.Throws<InvalidOperationException>(() => disk.ReadBlock(0, 1));
		var stats = disk.GetIOStatistics();
		Assert.Equal(3ul, stats.FailedReads);
		Assert.Equal(2ul, stats.FailedWrites);
		Assert.Equal(0ul, stats.ReadOperations);
		Assert.Equal(0ul, stats.WrittenBytes);
		Assert.Equal(3, controller.Calls);
		var readOnly = CreateDisk(new FakeController(), readOnly: true);
		Assert.False(readOnly.WriteBlock(0, 1, new byte[4096]));
		Assert.Equal(1ul, readOnly.GetIOStatistics().FailedWrites);
	}

	[Fact]
	public void PartitionRequestsAreCountedOnceOnTheUnderlyingDisk()
	{
		var disk = CreateDisk(new FakeController());
		var partition = new PartitionDeviceDriver
		{
			Device = new Device { Parent = disk.Device, Configuration = new DiskPartitionConfiguration { StartLBA = 10, TotalBlocks = 20 } }
		};
		disk.Device.DeviceDriver = disk;
		partition.Initialize();
		partition.Start();
		Assert.True(partition.WriteBlock(0, 2, new byte[8192]));
		Assert.True(partition.ReadBlock(2, 1, new byte[4096]));
		Assert.False(partition.ReadBlock(20, 1, new byte[4096]));
		var stats = disk.GetIOStatistics();
		Assert.Equal(1ul, stats.ReadOperations);
		Assert.Equal(1ul, stats.WriteOperations);
		Assert.Equal(1ul, stats.ReadBlocks);
		Assert.Equal(2ul, stats.WrittenBlocks);
		Assert.Equal(0ul, stats.FailedReads);
	}

	[Fact]
	public void ConcurrentUpdatesAndSnapshotsRemainConsistent()
	{
		var disk = CreateDisk(new FakeController());
		Parallel.For(0, 8, _ =>
		{
			var buffer = new byte[4096];
			for (var index = 0; index < 1000; index++)
			{
				Assert.True(disk.ReadBlock(0, 1, buffer));
				var snapshot = disk.GetIOStatistics();
				Assert.Equal(snapshot.ReadOperations, snapshot.ReadBlocks);
				Assert.Equal(snapshot.ReadBlocks * 4096, snapshot.ReadBytes);
			}
		});
		var stats = disk.GetIOStatistics();
		Assert.Equal(8000ul, stats.ReadOperations);
		Assert.Equal(8000ul * 4096, stats.ReadBytes);
	}

	private sealed class FakeController : BaseDeviceDriver, IDiskControllerDevice
	{
		private int calls;
		public int Calls => calls;
		public bool Succeed = true;
		public uint MaximumDriveCount => 2;
		public override void Initialize() { }
		public bool Open(uint drive) => true;
		public bool Release(uint drive) => true;
		public uint GetSectorSize(uint drive) => 4096;
		public ulong GetTotalSectors(uint drive) => 100;
		public bool CanWrite(uint drive) => true;
		public bool ReadBlock(uint drive, ulong block, uint count, byte[] data) { Interlocked.Increment(ref calls); return Succeed; }
		public bool WriteBlock(uint drive, ulong block, uint count, byte[] data) { Interlocked.Increment(ref calls); return Succeed; }
	}
}
