// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading.Tasks;
using Mosa.DeviceSystem.Network;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class NetworkDeviceStatisticsTests
{
	[Fact]
	public void SnapshotReportsActivityAndDoesNotChangeAfterCollection()
	{
		var counters = new NetworkDeviceCounters();
		var empty = counters.GetSnapshot();
		counters.RecordTransmit(60);
		counters.RecordTransmit(100);
		counters.RecordTransmitRejected();
		counters.RecordReceive(80);
		counters.RecordReceiveError();

		var snapshot = counters.GetSnapshot();
		Assert.Equal(0ul, empty.TransmitPackets);
		Assert.Equal(2ul, snapshot.TransmitPackets);
		Assert.Equal(160ul, snapshot.TransmitBytes);
		Assert.Equal(1ul, snapshot.TransmitRejected);
		Assert.Equal(1ul, snapshot.ReceivePackets);
		Assert.Equal(80ul, snapshot.ReceiveBytes);
		Assert.Equal(1ul, snapshot.ReceiveErrors);

		counters.RecordReceive(20);
		Assert.Equal(1ul, snapshot.ReceivePackets);
		Assert.Equal(100ul, counters.GetSnapshot().ReceiveBytes);
	}

	[Fact]
	public void ByteCountersAccumulateBeyond32Bits()
	{
		var counters = new NetworkDeviceCounters();
		counters.RecordTransmit(uint.MaxValue);
		counters.RecordTransmit(5);
		counters.RecordReceive(uint.MaxValue);
		counters.RecordReceive(9);

		var snapshot = counters.GetSnapshot();
		Assert.Equal(4294967300ul, snapshot.TransmitBytes);
		Assert.Equal(4294967304ul, snapshot.ReceiveBytes);
	}

	[Fact]
	public void ConcurrentUpdatesAndSnapshotsRemainConsistent()
	{
		var counters = new NetworkDeviceCounters();
		Parallel.For(0, 10000, i =>
		{
			counters.RecordTransmit(64);
			counters.RecordReceive(128);
			if ((i & 1) == 0)
				counters.RecordTransmitRejected();
			else
				counters.RecordReceiveError();
			var snapshot = counters.GetSnapshot();
			Assert.Equal(snapshot.TransmitPackets * 64, snapshot.TransmitBytes);
			Assert.Equal(snapshot.ReceivePackets * 128, snapshot.ReceiveBytes);
		});

		var result = counters.GetSnapshot();
		Assert.Equal(10000ul, result.TransmitPackets);
		Assert.Equal(640000ul, result.TransmitBytes);
		Assert.Equal(5000ul, result.TransmitRejected);
		Assert.Equal(10000ul, result.ReceivePackets);
		Assert.Equal(1280000ul, result.ReceiveBytes);
		Assert.Equal(5000ul, result.ReceiveErrors);
	}
}
