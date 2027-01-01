// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOBlockProtocolTests
{
	[Fact]
	public void InitializeReadsCapacityAndNegotiatesOnlySupportedFeatures()
	{
		var fixture = new Fixture(300);
		fixture.Protocol.Initialize();

		Assert.Equal(300UL, fixture.Protocol.SectorCount);
		Assert.Equal(1u, fixture.Transport.DriverFeatures[1]);
		Assert.Equal(1u << (int)VirtIOBlockProtocol.ReadOnlyFeature, fixture.Transport.DriverFeatures[0]);
		Assert.Contains("configure:0:4", fixture.Transport.Operations);
		Assert.True(fixture.Protocol.DeviceReadOnly);
		fixture.Dispose();
	}

	[Fact]
	public void ReadUsesThreeDescriptorsAndExactCompletionLength()
	{
		var fixture = new Fixture(300);
		fixture.Initialize();
		var output = new byte[512];
		fixture.Wait.BeforePoll = () => fixture.CompleteRead(513, 0x5A);

		Assert.True(fixture.Protocol.ReadBlock(7, 1, output));

		Assert.Equal(7UL, fixture.Header.Read64(8));
		Assert.Equal(0u, fixture.Header.Read32(0));
		Assert.Equal(0u, fixture.Header.Read32(4));
		Assert.Equal((ushort)(VirtIOQueue.DescriptorNext | VirtIOQueue.DescriptorWrite), fixture.Descriptors.Read16(28));
		Assert.Equal(VirtIOQueue.DescriptorNext, fixture.Descriptors.Read16(12));
		Assert.Equal(VirtIOQueue.DescriptorWrite, fixture.Descriptors.Read16(44));
		Assert.Equal(0x5A, output[0]);
		Assert.Equal(0x5A, output[511]);
		fixture.Dispose();
	}

	[Fact]
	public void ReadChunksLargeRequestsAndHonorsSectorOffsets()
	{
		var fixture = new Fixture(300);
		fixture.Initialize();
		var output = new byte[129 * 512];
		var requests = new List<ulong>();
		fixture.Wait.BeforePoll = () =>
		{
			requests.Add(fixture.Header.Read64(8));
			var sectors = requests.Count == 1 ? 128u : 1u;
			fixture.CompleteRead(sectors * 512 + 1, (byte)requests.Count);
			if (requests.Count == 2)
				fixture.Wait.BeforePoll = null;
		};

		Assert.True(fixture.Protocol.ReadBlock(3, 129, output));

		Assert.Equal(new ulong[] { 3, 131 }, requests);
		Assert.Equal(1, output[0]);
		Assert.Equal(2, output[128 * 512]);
		fixture.Dispose();
	}

	[Fact]
	public void InvalidRangesAndShortBuffersDoNotSubmit()
	{
		var fixture = new Fixture(2);
		fixture.Initialize();
		var operations = fixture.Transport.Operations.Count;

		Assert.False(fixture.Protocol.ReadBlock(2, 1, new byte[512]));
		Assert.False(fixture.Protocol.ReadBlock(1, 2, new byte[512]));
		Assert.False(fixture.Protocol.ReadBlock(0, 1, new byte[511]));
		Assert.True(fixture.Protocol.ReadBlock(2, 0, Array.Empty<byte>()));
		Assert.Equal(operations, fixture.Transport.Operations.Count);
		fixture.Dispose();
	}

	[Fact]
	public void MalformedCompletionQuarantinesAndRetainsBuffersUntilReset()
	{
		var fixture = new Fixture(2);
		fixture.Initialize();
		fixture.Wait.BeforePoll = () => fixture.CompleteRead(512, 0);

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.ReadBlock(0, 1, new byte[512]));

		Assert.False(fixture.Device.IsActive);
		Assert.All(fixture.Allocations, allocation => Assert.False(allocation.Disposed));
		fixture.Dispose();
		Assert.All(fixture.Allocations, allocation => Assert.True(allocation.Disposed));
	}

	[Fact]
	public void DeviceErrorStatusQuarantinesWithoutCopyingPayload()
	{
		var fixture = new Fixture(2);
		fixture.Initialize();
		var output = new byte[512];
		fixture.Wait.BeforePoll = () => fixture.CompleteRead(513, 0x5A, 1);

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.ReadBlock(0, 1, output));

		Assert.All(output, value => Assert.Equal(0, value));
		Assert.False(fixture.Device.IsActive);
		fixture.Dispose();
	}

	private sealed class Fixture : IDisposable
	{
		private readonly FakeVirtIOMemoryAllocator allocator = new();
		private bool initialized;

		public Fixture(ulong sectors)
		{
			Transport = new FakeVirtIOProtocolTransport(2, 0);
			Transport.OfferedFeatures[0] = 1u << (int)VirtIOBlockProtocol.ReadOnlyFeature;
			Transport.OfferedFeatures[1] = 1;
			Write64(Transport.Configuration, 0, sectors);
			Wait = new FakeVirtIOProtocolWait();
			Device = new VirtIODevice(Transport, Wait, new VirtIOBlockFeaturePolicy(), 16);
			Protocol = new VirtIOBlockProtocol(Device, Wait, allocator, new FakeVirtIOMemoryOrdering(), 16);
		}

		public FakeVirtIOProtocolTransport Transport { get; }
		public FakeVirtIOProtocolWait Wait { get; }
		public VirtIODevice Device { get; }
		public VirtIOBlockProtocol Protocol { get; }
		public List<FakeVirtIOMemory> Allocations => allocator.Allocations;
		public FakeVirtIOMemory Descriptors => Find(Transport.GetQueueAddresses(0).Descriptor);
		public FakeVirtIOMemory Available => Find(Transport.GetQueueAddresses(0).Available);
		public FakeVirtIOMemory Used => Find(Transport.GetQueueAddresses(0).Used);
		public FakeVirtIOMemory Header => Allocations[^3];
		public FakeVirtIOMemory Data => Allocations[^2];
		public FakeVirtIOMemory Status => Allocations[^1];

		public void Initialize()
		{
			Protocol.Initialize();
			initialized = true;
		}

		public void CompleteRead(uint length, byte fill, byte status = 0)
		{
			for (var index = 0u; index < Data.Size; index++)
				Data.Write8(index, fill);
			Status.Write8(0, status);
			Transport.Complete(0, Available, Used, length);
		}

		public void Dispose()
		{
			if (initialized || Device.State != VirtIODeviceState.Reset)
				Protocol.TryDispose(out _);
		}

		private FakeVirtIOMemory Find(ulong address)
		{
			foreach (var allocation in Allocations)
				if (allocation.DeviceAddress == address)
					return allocation;
			throw new InvalidOperationException("Queue DMA region was not found");
		}

		private static void Write64(byte[] bytes, int offset, ulong value)
		{
			for (var index = 0; index < 8; index++)
				bytes[offset + index] = (byte)(value >> (index * 8));
		}
	}
}
