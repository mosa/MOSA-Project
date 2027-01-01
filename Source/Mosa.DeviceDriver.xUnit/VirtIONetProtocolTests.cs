// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIONetProtocolTests
{
	[Fact]
	public void InitializeNegotiatesMacAndVersion1AndReadsConfiguration()
	{
		var fixture = new Fixture();
		fixture.Transport.OfferedFeatures[0] = 1u << (int)VirtIONetProtocol.MacFeature;
		fixture.Transport.OfferedFeatures[1] = 1;
		fixture.Transport.Configuration[0] = 0x02;
		fixture.Transport.Configuration[1] = 0x11;
		fixture.Transport.Configuration[5] = 0x66;

		fixture.Protocol.Initialize();

		Assert.Equal(new byte[] { 0x02, 0x11, 0, 0, 0, 0x66 }, fixture.Protocol.MACAddress);
		Assert.Equal(1u << (int)VirtIONetProtocol.MacFeature, fixture.Transport.DriverFeatures[0]);
		Assert.Equal(1u, fixture.Transport.DriverFeatures[1]);
		Assert.Equal(6 + VirtIONetProtocol.ReceiveBufferCount + 1, fixture.Allocations.Count);
		fixture.Dispose();
	}

	[Fact]
	public void InitializeDoesNotNegotiateOfferedMergeableReceiveBuffers()
	{
		var fixture = new Fixture();
		fixture.Transport.OfferedFeatures[0] |= 1u << 15;

		fixture.Protocol.Initialize();

		Assert.Equal(1u << (int)VirtIONetProtocol.MacFeature, fixture.Transport.DriverFeatures[0]);
		Assert.Equal(1u, fixture.Transport.DriverFeatures[1]);
		fixture.Dispose();
	}

	[Fact]
	public void InitializeRejectsMissingMacBeforeCreatingQueues()
	{
		var fixture = new Fixture();
		fixture.Transport.OfferedFeatures[0] = 0;
		fixture.Transport.OfferedFeatures[1] = 1;

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.Initialize());

		Assert.Empty(fixture.Allocations);
		Assert.All(fixture.Transport.DriverFeatures, word => Assert.Equal(0u, word));
		fixture.Dispose();
	}

	[Fact]
	public void SendPacketUsesTwelveByteHeaderAndZeroNumBuffers()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		var packet = new byte[] { 9, 1, 2, 3, 4, 8 };
		fixture.Wait.BeforePoll = () => fixture.CompleteTransmit(0);

		Assert.True(fixture.Protocol.SendPacket(packet, 1, 4));

		var transmit = fixture.TransmitMemory;
		Assert.Equal(0, transmit.Read8(0));
		Assert.Equal(0, transmit.Read8(1));
		Assert.Equal(0, transmit.Read16(10));
		Assert.Equal(1, transmit.Read8(VirtIONetProtocol.HeaderSize));
		Assert.Equal(4, transmit.Read8(VirtIONetProtocol.HeaderSize + 3));
		Assert.Equal(0, transmit.Read8(VirtIONetProtocol.HeaderSize + 4));
		Assert.Contains("notify:1", fixture.Transport.Operations);
		fixture.Dispose();
	}

	[Fact]
	public void SendPacketRejectsInvalidRangesWithoutSubmission()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		var operations = fixture.Transport.Operations.Count;

		Assert.False(fixture.Protocol.SendPacket(new byte[4], 0, 0));
		Assert.False(fixture.Protocol.SendPacket(new byte[4], 3, 2));
		Assert.False(fixture.Protocol.SendPacket(new byte[VirtIONetProtocol.MaximumPacketSize + 1], 0, VirtIONetProtocol.MaximumPacketSize + 1));
		Assert.Equal(operations, fixture.Transport.Operations.Count);
		fixture.Dispose();
	}

	[Fact]
	public void ReceivePacketUsesOneBufferAndDoesNotTruncate()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		var output = new byte[4];
		Assert.Equal(0, fixture.Protocol.ReceivePacket(output));
		var receive = fixture.ReceiveMemory;
		receive.Write16(10, 1);
		receive.Write8(VirtIONetProtocol.HeaderSize, 0xA1);
		receive.Write8(VirtIONetProtocol.HeaderSize + 1, 0xB2);
		fixture.CompleteReceive(VirtIONetProtocol.HeaderSize + 2);

		Assert.Equal(2, fixture.Protocol.ReceivePacket(output));
		Assert.Equal(0xA1, output[0]);
		Assert.Equal(0xB2, output[1]);

		Assert.Equal(0, fixture.Protocol.ReceivePacket(output));
		receive.Write16(10, 1);
		fixture.CompleteReceive(VirtIONetProtocol.HeaderSize + 4);
		Assert.Equal(-1, fixture.Protocol.ReceivePacket(new byte[2]));
		Assert.True(fixture.Device.IsActive);
		fixture.Dispose();
	}

	[Fact]
	public void ReceivePacketAcceptsLegacyQemuZeroBufferCount()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		var output = new byte[2];
		fixture.ReceiveMemory.Write16(10, 0);
		fixture.ReceiveMemory.Write8(VirtIONetProtocol.HeaderSize, 0xA1);
		fixture.ReceiveMemory.Write8(VirtIONetProtocol.HeaderSize + 1, 0xB2);
		fixture.CompleteReceive(VirtIONetProtocol.HeaderSize + 2);

		Assert.Equal(2, fixture.Protocol.ReceivePacket(output));
		Assert.Equal(0xA1, output[0]);
		Assert.Equal(0xB2, output[1]);
		Assert.True(fixture.Device.IsActive);
		fixture.Dispose();
	}

	[Fact]
	public void ReceiveRejectsInvalidUsedLengthBeforeDestinationValidation()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		Assert.Equal(0, fixture.Protocol.ReceivePacket(new byte[8]));
		fixture.ReceiveMemory.Write16(10, 1);
		fixture.CompleteReceive(VirtIONetProtocol.ReceiveBufferSize + 1);

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.ReceivePacket(new byte[8]));
		Assert.False(fixture.Device.IsActive);
		fixture.Dispose();
	}

	[Fact]
	public void ReceiveRejectsUnexpectedBufferCountAndUsedLength()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		Assert.Equal(0, fixture.Protocol.ReceivePacket(new byte[8]));
		fixture.ReceiveMemory.Write16(10, 2);
		fixture.CompleteReceive(VirtIONetProtocol.HeaderSize);
		var availableIndex = fixture.Device.Queues[0].Queue.AvailableIndex;

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.ReceivePacket(new byte[8]));
		Assert.False(fixture.Device.IsActive);
		Assert.Equal(availableIndex, fixture.Device.Queues[0].Queue.AvailableIndex);
		Assert.All(fixture.Allocations, allocation => Assert.False(allocation.Disposed));
		fixture.Dispose();
	}

	[Fact]
	public void ReceivePoolPostsAllBuffersAndRepostsCompletedSlotsIndependently()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		var output = new byte[8];
		Assert.Equal(VirtIONetProtocol.ReceiveBufferCount, fixture.Device.Queues[0].Queue.AvailableIndex);
		Assert.Equal(VirtIONetProtocol.ReceiveBufferCount, fixture.Device.Queues[0].Queue.OutstandingCount);
		Assert.Equal(0, fixture.Protocol.ReceivePacket(output));
		Assert.Equal(VirtIONetProtocol.ReceiveBufferCount, fixture.Device.Queues[0].Queue.AvailableIndex);

		var firstHead = fixture.ReceiveAvailable.Read16(4);
		var secondHead = fixture.ReceiveAvailable.Read16(6);
		var firstAddress = fixture.ReceiveDescriptors.Read64((uint)firstHead * 16);
		var secondAddress = fixture.ReceiveDescriptors.Read64((uint)secondHead * 16);
		var first = fixture.FindForTest(firstAddress);
		var second = fixture.FindForTest(secondAddress);
		first.Write16(10, 1);
		first.Write8(VirtIONetProtocol.HeaderSize, 0x5A);
		second.Write16(10, 1);
		second.Write8(VirtIONetProtocol.HeaderSize, 0xA5);
		fixture.CompleteReceive(secondHead, second, VirtIONetProtocol.HeaderSize + 1);
		fixture.CompleteReceive(firstHead, first, VirtIONetProtocol.HeaderSize + 1);

		Assert.Equal(1, fixture.Protocol.ReceivePacket(output));
		Assert.Equal(0xA5, output[0]);
		Assert.Equal(1, fixture.Protocol.ReceivePacket(output));
		Assert.Equal(0x5A, output[0]);
		Assert.Equal(VirtIONetProtocol.ReceiveBufferCount + 2, fixture.Device.Queues[0].Queue.AvailableIndex);
		Assert.Equal(VirtIONetProtocol.ReceiveBufferCount, fixture.Device.Queues[0].Queue.OutstandingCount);
		Assert.True(fixture.Device.IsActive);
		fixture.Dispose();
	}

	[Fact]
	public void TransmitTimeoutQuarantinesDeviceAndRetainsBuffers()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		fixture.Wait.Result = false;

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.SendPacket(new byte[] { 1 }, 0, 1));

		Assert.False(fixture.Device.IsActive);
		Assert.All(fixture.Allocations, allocation => Assert.False(allocation.Disposed));
		fixture.Dispose();
	}

	private sealed class Fixture : IDisposable
	{
		private readonly FakeVirtIOMemoryAllocator allocator = new FakeVirtIOMemoryAllocator();
		private bool initialized;

		public Fixture()
		{
			Transport = new FakeVirtIOProtocolTransport(1, 0, 1);
			Transport.OfferedFeatures[0] = 1u << (int)VirtIONetProtocol.MacFeature;
			Transport.OfferedFeatures[1] = 1;
			Wait = new FakeVirtIOProtocolWait();
			Device = new VirtIODevice(Transport, Wait, new VirtIONetFeaturePolicy(), 16);
			Protocol = new VirtIONetProtocol(Device, Wait, allocator, new FakeVirtIOMemoryOrdering(), 16);
		}

		public FakeVirtIOProtocolTransport Transport { get; }
		public FakeVirtIOProtocolWait Wait { get; }
		public VirtIODevice Device { get; }
		public VirtIONetProtocol Protocol { get; }
		public List<FakeVirtIOMemory> Allocations => allocator.Allocations;
		public FakeVirtIOMemory ReceiveMemory
		{
			get
			{
				var availableIndex = (ushort)(ReceiveAvailable.Read16(2) - 1);
				var head = ReceiveAvailable.Read16(4 + (uint)(availableIndex % VirtIONetProtocol.ReceiveBufferCount) * 2);
				return FindForTest(ReceiveDescriptors.Read64((uint)head * 16));
			}
		}
		public FakeVirtIOMemory TransmitMemory => Allocations[^1];
		public FakeVirtIOMemory ReceiveDescriptors => Find(Transport.GetQueueAddresses(0).Descriptor);
		public FakeVirtIOMemory ReceiveAvailable => Find(Transport.GetQueueAddresses(0).Available);
		public FakeVirtIOMemory ReceiveUsed => Find(Transport.GetQueueAddresses(0).Used);

		public void Initialize()
		{
			Protocol.Initialize();
			initialized = true;
			Assert.Equal(6 + VirtIONetProtocol.ReceiveBufferCount + 1, Allocations.Count);
		}

		public void CompleteTransmit(uint length)
		{
			Transport.Complete(1, Allocations[4], Allocations[5], length);
		}

		public void CompleteReceive(uint length)
		{
			var availableIndex = (ushort)(ReceiveAvailable.Read16(2) - 1);
			var head = ReceiveAvailable.Read16(4 + (uint)(availableIndex % VirtIONetProtocol.ReceiveBufferCount) * 2);
			CompleteReceive(head, FindForTest(ReceiveDescriptors.Read64((uint)head * 16)), length);
		}

		public void CompleteReceive(ushort head, FakeVirtIOMemory memory, uint length)
		{
			var index = ReceiveUsed.Read16(2);
			ReceiveUsed.Write32(4 + (uint)(index % VirtIONetProtocol.ReceiveBufferCount) * 8, head);
			ReceiveUsed.Write32(8 + (uint)(index % VirtIONetProtocol.ReceiveBufferCount) * 8, length);
			ReceiveUsed.Write16(2, (ushort)(index + 1));
		}

		public FakeVirtIOMemory FindForTest(ulong address) => Find(address);

		private FakeVirtIOMemory Find(ulong address)
		{
			foreach (var allocation in Allocations)
				if (allocation.DeviceAddress == address)
					return allocation;
			throw new InvalidOperationException("Network DMA region was not found");
		}

		public void Dispose()
		{
			if (initialized || Device.State != VirtIODeviceState.Reset)
				Protocol.TryDispose(out _);
		}
	}
}
