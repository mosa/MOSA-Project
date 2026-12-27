// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOGPUProtocolTests
{
	[Fact]
	public void GpuDeviceTypesUseConsistentAcronymCasing()
	{
		Assert.Equal("VirtIOGPU", typeof(VirtIOGPU).Name);
		Assert.Equal("VirtIOGPUProtocol", typeof(VirtIOGPUProtocol).Name);
		Assert.Equal("IVirtIOGPUDeviceProtocol", typeof(IVirtIOGPUDeviceProtocol).Name);
		Assert.Equal("VirtIOGPUFeaturePolicy", typeof(VirtIOGPUFeaturePolicy).Name);
		Assert.DoesNotContain(typeof(VirtIOGPU).Assembly.GetTypes(), type =>
			type.Namespace == typeof(VirtIOGPU).Namespace
			&& (type.Name.StartsWith("VirtIOGpu", StringComparison.Ordinal)
				|| type.Name.StartsWith("IVirtIOGpu", StringComparison.Ordinal)));
	}

	[Fact]
	public void InitializeUsesOnlyVersion1AndValidatesScanouts()
	{
		var fixture = new Fixture();
		fixture.Transport.OfferedFeatures[0] = 0xFFFFFFFF;
		fixture.Transport.OfferedFeatures[1] = 0xFFFFFFFF;
		fixture.WriteScanouts(1);

		fixture.Protocol.Initialize();

		Assert.Equal(0u, fixture.Transport.DriverFeatures[0]);
		Assert.Equal(1u, fixture.Transport.DriverFeatures[1]);
		Assert.Equal(5, fixture.Allocations.Count);
		fixture.Dispose();
	}

	[Fact]
	public void DisplayInfoReturnsEnabledScanoutDimensions()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		fixture.Wait.BeforePoll = () =>
		{
			Assert.Equal(0x0100u, fixture.RequestMemory.Read32(0));
			fixture.ResponseMemory.Write32(32, 1280);
			fixture.ResponseMemory.Write32(36, 720);
			fixture.ResponseMemory.Write32(40, 1);
			fixture.CompleteCommand(408, 0x1101);
		};

		Assert.True(fixture.Protocol.TryGetDisplaySize(out var width, out var height));
		Assert.Equal((1280u, 720u), (width, height));
		fixture.Dispose();
	}

	[Fact]
	public void DisplayInfoRejectsTruncatedResponses()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		fixture.Wait.BeforePoll = () => fixture.CompleteCommand(24, 0x1101);

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.TryGetDisplaySize(out _, out _));
		Assert.False(fixture.Device.IsActive);
		fixture.Dispose();
	}

	[Fact]
	public void CreateResourceEncodesCreateBackingAndScanoutCommands()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		var commands = new List<uint>();
		fixture.Wait.BeforePoll = () =>
		{
			var request = fixture.RequestMemory;
			commands.Add(request.Read32(0));
			if (commands.Count == 1)
			{
				Assert.Equal(1u, request.Read32(24));
				Assert.Equal(1u, request.Read32(28));
				Assert.Equal(640u, request.Read32(32));
				Assert.Equal(480u, request.Read32(36));
			}
			else if (commands.Count == 2)
			{
				Assert.Equal(1u, request.Read32(24));
				Assert.Equal(1u, request.Read32(28));
				Assert.Equal(0x123456789AUL, request.Read64(32));
				Assert.Equal(640u * 480u * 4u, request.Read32(40));
			}
			else
			{
				Assert.Equal(0u, request.Read32(24));
				Assert.Equal(0u, request.Read32(28));
				Assert.Equal(640u, request.Read32(32));
				Assert.Equal(480u, request.Read32(36));
				Assert.Equal(0u, request.Read32(40));
				Assert.Equal(1u, request.Read32(44));
			}
			fixture.CompleteCommand();
		};

		fixture.Protocol.CreateResource(640, 480, 0x123456789AUL, 640 * 480 * 4);

		Assert.Equal(new uint[] { 0x0101, 0x0106, 0x0103 }, commands);
		fixture.Dispose();
	}

	[Fact]
	public void UpdateUsesNonOriginRectangleAndByteOffset()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		fixture.CreateAttachedResource();
		var commands = new List<uint>();
		fixture.Wait.BeforePoll = () =>
		{
			var request = fixture.RequestMemory;
			commands.Add(request.Read32(0));
			if (commands.Count == 1)
			{
				Assert.Equal(3u, request.Read32(24));
				Assert.Equal(2u, request.Read32(28));
				Assert.Equal(5u, request.Read32(32));
				Assert.Equal(4u, request.Read32(36));
				Assert.Equal(((ulong)2 * 640 + 3) * 4, request.Read64(40));
				Assert.Equal(1u, request.Read32(48));
			}
			fixture.CompleteCommand();
		};

		fixture.Protocol.Update(3, 2, 5, 4, 640, 480);

		Assert.Equal(new uint[] { 0x0105, 0x0104 }, commands);
		fixture.Dispose();
	}

	[Fact]
	public void DestroyResourceDetachesBeforeUnref()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		fixture.CreateAttachedResource();
		var commands = new List<uint>();
		fixture.Wait.BeforePoll = () =>
		{
			commands.Add(fixture.RequestMemory.Read32(0));
			fixture.CompleteCommand();
		};

		fixture.Protocol.DestroyResource();

		Assert.Equal(new uint[] { 0x0107, 0x0102 }, commands);
		fixture.Dispose();
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(23u)]
	[InlineData(25u)]
	public void ResponseMustContainExactlyOneControlHeader(uint length)
	{
		var fixture = new Fixture();
		fixture.Initialize();
		fixture.CreateAttachedResource();
		fixture.Wait.BeforePoll = () => fixture.CompleteCommand(length, 0x1100, 1, fixture.RequestMemory.Read64(8));

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.DestroyResource());
		Assert.False(fixture.Device.IsActive);
		fixture.Dispose();
	}

	[Fact]
	public void ResponseTypeAndFenceAreValidated()
	{
		var fixture = new Fixture();
		fixture.Initialize();
		fixture.CreateAttachedResource();
		fixture.Wait.BeforePoll = () => fixture.CompleteCommand(24, 0x1200, 1, fixture.RequestMemory.Read64(8));
		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.DestroyResource());
		Assert.False(fixture.Device.IsActive);
		fixture.Dispose();

		fixture = new Fixture();
		fixture.Initialize();
		fixture.CreateAttachedResource();
		fixture.Wait.BeforePoll = () => fixture.CompleteCommand(24, 0x1100, 0, fixture.RequestMemory.Read64(8));
		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.DestroyResource());
		Assert.False(fixture.Device.IsActive);
		fixture.Dispose();
	}

	private sealed class Fixture : IDisposable
	{
		private readonly FakeVirtIOMemoryAllocator allocator = new FakeVirtIOMemoryAllocator();
		private bool initialized;

		public Fixture()
		{
			Transport = new FakeVirtIOProtocolTransport(16, 0);
			Transport.OfferedFeatures[1] = 1;
			Wait = new FakeVirtIOProtocolWait();
			Device = new VirtIODevice(Transport, Wait, new VirtIOGPUFeaturePolicy(), 16);
			Protocol = new VirtIOGPUProtocol(Device, Wait, allocator, new FakeVirtIOMemoryOrdering(), 16);
		}

		public FakeVirtIOProtocolTransport Transport { get; }
		public FakeVirtIOProtocolWait Wait { get; }
		public VirtIODevice Device { get; }
		public VirtIOGPUProtocol Protocol { get; }
		public List<FakeVirtIOMemory> Allocations => allocator.Allocations;
		public FakeVirtIOMemory RequestMemory => Allocations[3];
		public FakeVirtIOMemory ResponseMemory => Allocations[4];

		public void WriteScanouts(uint value)
		{
			Transport.Configuration[8] = (byte)value;
			Transport.Configuration[9] = (byte)(value >> 8);
			Transport.Configuration[10] = (byte)(value >> 16);
			Transport.Configuration[11] = (byte)(value >> 24);
		}

		public void Initialize()
		{
			WriteScanouts(1);
			Protocol.Initialize();
			initialized = true;
			Assert.Equal(5, Allocations.Count);
		}

		public void CreateAttachedResource()
		{
			Wait.BeforePoll = () => CompleteCommand();
			Protocol.CreateResource(640, 480, 0x123456789A, 640 * 480 * 4);
			Wait.BeforePoll = null;
		}

		public void CompleteCommand(uint length = 24, uint type = 0x1100, uint flags = 1, ulong fence = 0)
		{
			ResponseMemory.Write32(0, type);
			ResponseMemory.Write32(4, flags);
			ResponseMemory.Write64(8, fence == 0 ? RequestMemory.Read64(8) : fence);
			Transport.Complete(0, Allocations[1], Allocations[2], length);
		}

		public void Dispose()
		{
			if (initialized || Device.State != VirtIODeviceState.Reset)
				Protocol.TryDispose(out _);
		}
	}
}
