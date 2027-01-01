// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOProtocolSafetyTests
{
	[Fact]
	public void GpuRejectsInvalidRectanglesAndMismatchedDimensionsBeforeSubmission()
	{
		var fixture = new GpuFixture();
		fixture.CreateResource(640, 480);
		var operations = fixture.Transport.Operations.Count;

		AssertInvalidUpdate(fixture.Protocol, 0, 0, 0, 1, 640, 480, "zero width");
		AssertInvalidUpdate(fixture.Protocol, 0, 0, 1, 0, 640, 480, "zero height");
		AssertInvalidUpdate(fixture.Protocol, 640, 0, 1, 1, 640, 480, "x outside");
		AssertInvalidUpdate(fixture.Protocol, 0, 480, 1, 1, 640, 480, "y outside");
		AssertInvalidUpdate(fixture.Protocol, 639, 479, 2, 1, 640, 480, "width outside");
		AssertInvalidUpdate(fixture.Protocol, 0, 479, 1, 2, 640, 480, "height outside");
		Assert.Throws<ArgumentException>(() => fixture.Protocol.Update(0, 0, 1, 1, uint.MaxValue, 2));
		Assert.Throws<ArgumentException>(() => fixture.Protocol.Update(0, 0, 1, 1, 1, 1));
		Assert.Equal(operations, fixture.Transport.Operations.Count);
		Assert.True(fixture.Device.IsActive);
		fixture.Dispose();
	}

	[Fact]
	public void GpuRejectsMismatchedBackingExtentAndAddressOverflow()
	{
		var fixture = new GpuFixture();
		var operations = fixture.Transport.Operations.Count;

		Assert.Throws<ArgumentException>(() => fixture.Protocol.CreateResource(2, 2, 0x1000, 4));
		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Protocol.CreateResource(1, 1, ulong.MaxValue, 4));
		Assert.Equal(operations, fixture.Transport.Operations.Count);
		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.DestroyResource());
		fixture.Dispose();
	}

	[Fact]
	public void GpuCompletesCommandsAcrossAvailableAndUsedRingWrap()
	{
		var fixture = new GpuFixture();
		fixture.CreateResource(1, 1);
		var queue = fixture.Device.Queues[0].Queue;
		fixture.Available.Write16(2, ushort.MaxValue);
		fixture.Used.Write16(2, ushort.MaxValue);
		SetPrivateUShort(queue, "availableIndex", ushort.MaxValue);
		SetPrivateUShort(queue, "lastUsedIndex", ushort.MaxValue);
		var heads = new List<ushort>();
		fixture.Wait.BeforePoll = () =>
		{
			var availableIndex = (ushort)(fixture.Available.Read16(2) - 1);
			heads.Add(fixture.Available.Read16(4 + (uint)(availableIndex % 8) * 2));
			fixture.CompleteCommand();
		};

		fixture.Protocol.DestroyResource();

		Assert.Equal(1, queue.AvailableIndex);
		Assert.Equal(1, queue.LastUsedIndex);
		Assert.Equal(2, heads.Count);
		Assert.Equal(1, heads[0]);
		Assert.Equal(0, heads[1]);
		Assert.Equal(heads[0], fixture.Available.Read16(4 + (ushort.MaxValue % 8) * 2));
		Assert.Equal(heads[1], fixture.Available.Read16(4));
		Assert.Equal((uint)heads[0], fixture.Used.Read32(4 + (ushort.MaxValue % 8) * 8));
		Assert.Equal((uint)heads[1], fixture.Used.Read32(4));
		fixture.Dispose();
	}

	[Fact]
	public void PostPublicationSubmitFailureQuarantinesCommonDevice()
	{
		var fixture = new GpuFixture(new PostPublicationAllocator());
		fixture.CreateResource(1, 1);
		fixture.Allocator.Available.ThrowAfterWriteOffset = 2;

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.DestroyResource());

		Assert.False(fixture.Device.IsActive);
		Assert.Equal(VirtIODeviceState.Failed, fixture.Device.State);
		Assert.Equal(4, fixture.Allocator.AvailableMemory.Read16(2));
		fixture.Dispose();
	}

	private static void AssertInvalidUpdate(VirtIOGPUProtocol protocol, uint x, uint y, uint width, uint height, uint framebufferWidth, uint framebufferHeight, string name)
	{
		var exception = Record.Exception(() => protocol.Update(x, y, width, height, framebufferWidth, framebufferHeight));
		Assert.True(exception is ArgumentOutOfRangeException, $"{name}: {exception}");
	}

	private static void SetPrivateUShort(object instance, string fieldName, ushort value)
	{
		var field = instance.GetType().GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		Assert.NotNull(field);
		field.SetValue(instance, value);
	}

	private sealed class GpuFixture : IDisposable
	{
		private readonly FakeVirtIOMemoryAllocator allocator;

		public GpuFixture(PostPublicationAllocator allocator = null)
		{
			Allocator = allocator;
			this.allocator = allocator == null ? new FakeVirtIOMemoryAllocator() : null;
			Transport = new FakeVirtIOProtocolTransport(16, 0);
			Transport.OfferedFeatures[1] = 1;
			Transport.Configuration[8] = 1;
			Wait = new FakeVirtIOProtocolWait();
			Device = new VirtIODevice(Transport, Wait, new VirtIOGPUFeaturePolicy(), 16);
			Protocol = new VirtIOGPUProtocol(Device, Wait, (IVirtIOMemoryAllocator)allocator ?? this.allocator, new FakeVirtIOMemoryOrdering(), 16);
			Protocol.Initialize();
		}

		public FakeVirtIOProtocolTransport Transport { get; }
		public FakeVirtIOProtocolWait Wait { get; }
		public VirtIODevice Device { get; }
		public VirtIOGPUProtocol Protocol { get; }
		public PostPublicationAllocator Allocator { get; }
		public FakeVirtIOMemory Available => Memory(1);
		public FakeVirtIOMemory Used => Memory(2);
		public FakeVirtIOMemory Request => Memory(3);
		public FakeVirtIOMemory Response => Memory(4);

		public void CreateResource(uint width, uint height)
		{
			Wait.BeforePoll = CompleteCommand;
			Protocol.CreateResource(width, height, 0x1000, width * height * 4);
			Wait.BeforePoll = null;
		}

		public void CompleteCommand()
		{
			Response.Write32(0, VirtIOGPUProtocol.ResponseOkNoData);
			Response.Write32(4, VirtIOGPUProtocol.FenceFlag);
			Response.Write64(8, Request.Read64(8));
			Transport.Complete(0, Available, Used, VirtIOGPUProtocol.ResponseHeaderSize);
		}

		public void Dispose() => Protocol.TryDispose(out _);

		private FakeVirtIOMemory Memory(int index)
		{
			if (allocator != null)
				return allocator.Allocations[index];
			return Allocator.Memories[index];
		}
	}

	private sealed class PostPublicationAllocator : IVirtIOMemoryAllocator
	{
		private readonly FakeVirtIOMemoryAllocator inner = new FakeVirtIOMemoryAllocator();
		private int count;

		public List<FakeVirtIOMemory> Memories => inner.Allocations;
		public FaultInjectingVirtIOMemory Available { get; private set; }
		public FakeVirtIOMemory AvailableMemory { get; private set; }

		public IVirtIOMemory Allocate(uint size, uint alignment)
		{
			var memory = (FakeVirtIOMemory)inner.Allocate(size, alignment);
			if (count++ == 1)
			{
				AvailableMemory = memory;
				Available = new FaultInjectingVirtIOMemory(memory);
				return Available;
			}
			return memory;
		}
	}
}
