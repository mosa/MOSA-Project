// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIODeviceTests
{
	[Fact]
	public void InitializationNegotiatesFeaturesAndActivatesAfterDeviceSetup()
	{
		var transport = new FakeVirtIOTransport();
		var wait = new FakeVirtIOInitializationWait();
		var device = CreateInitializedDevice(transport, wait);
		transport.Operations.Clear();
		var allocator = new TrackingAllocator(transport.Allocations);

		device.Initialize(CreateFeatures(VirtIODevice.Version1Feature, VirtIODevice.EventIndexFeature), current =>
		{
			Assert.Equal(VirtIODeviceState.FeaturesNegotiated, current.State);
			Assert.Equal(VirtIOStatus.Acknowledge | VirtIOStatus.Driver | VirtIOStatus.FeaturesOk, transport.Status);
			current.CreateQueue(0, allocator, new FakeVirtIOMemoryOrdering());
			transport.Operations.Add("device-setup");
		});

		Assert.Equal(VirtIODeviceState.Active, device.State);
		Assert.True(device.NegotiatedFeatures.IsSet(VirtIODevice.Version1Feature));
		Assert.True(device.NegotiatedFeatures.IsSet(VirtIODevice.EventIndexFeature));
		Assert.Equal(1u, transport.DriverFeatures[1] & (1u << (int)(VirtIODevice.Version1Feature - 32)));
		var setup = transport.Operations.IndexOf("device-setup");
		var driverOk = transport.Operations.IndexOf("status:15");
		Assert.True(setup >= 0 && driverOk > setup);
		var queue = Assert.Single(device.Queues);
		Assert.Equal(0, queue.Index);
		Assert.Equal(8, queue.Queue.Size);
		device.Notify(0);
		Assert.Equal("notify:0", transport.Operations[transport.Operations.Count - 1]);
		device.Dispose();
	}

	[Fact]
	public void MissingVersion1OrRejectedFeaturesFailWithoutDeviceSetup()
	{
		var transport = new FakeVirtIOTransport();
		transport.OfferedFeatures[1] = 0;
		var device = new VirtIODevice(transport, new FakeVirtIOInitializationWait());
		device.Reset();
		var setupCalled = false;

		Assert.Throws<NotSupportedException>(() => device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), _ => setupCalled = true));

		Assert.False(setupCalled);
		Assert.Equal(VirtIODeviceState.Failed, device.State);
		Assert.Throws<InvalidOperationException>(() => device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), _ => { }));
		device.Dispose();
	}

	[Fact]
	public void FeaturesOkReadbackFailurePreventsQueueSetupAndDriverOk()
	{
		var transport = new FakeVirtIOTransport { ClearFeaturesOkOnRead = true };
		var device = new VirtIODevice(transport, new FakeVirtIOInitializationWait());
		device.Reset();
		transport.ClearFeaturesOkOnRead = true;
		var setupCalled = false;

		Assert.Throws<InvalidOperationException>(() => device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), _ => setupCalled = true));

		Assert.False(setupCalled);
		Assert.Empty(device.Queues);
		Assert.DoesNotContain(transport.Operations, operation => operation.StartsWith("configure:", StringComparison.Ordinal));
		Assert.Equal(VirtIODeviceState.Failed, device.State);
		device.Dispose();
	}

	[Fact]
	public void NotificationsRequireActiveDeviceAndKnownQueue()
	{
		var transport = new FakeVirtIOTransport();
		var device = new VirtIODevice(transport, new FakeVirtIOInitializationWait());
		device.Reset();

		Assert.Throws<InvalidOperationException>(() => device.Notify(0));
		device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), current => current.CreateQueue(0, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering()));
		Assert.Throws<ArgumentOutOfRangeException>(() => device.Notify(1));
		device.Dispose();
	}

	[Fact]
	public void ResetTimeoutDoesNotClearQueueOwnership()
	{
		var transport = new FakeVirtIOTransport();
		var wait = new FakeVirtIOInitializationWait();
		var device = new VirtIODevice(transport, wait);
		device.Reset();
		var allocator = new TrackingAllocator(transport.Allocations);
		device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), current => current.CreateQueue(0, allocator, new FakeVirtIOMemoryOrdering()));
		var allocations = transport.Allocations;
		wait.Result = false;

		Assert.Throws<InvalidOperationException>(() => device.Reset());

		Assert.Single(device.Queues);
		Assert.Equal(VirtIODeviceState.Failed, device.State);
		Assert.False(device.IsActive);
		Assert.Throws<InvalidOperationException>(() => device.Notify(0));
		Assert.All(allocations, allocation => Assert.False(allocation.Disposed));
		wait.Result = true;
		device.Dispose();
		Assert.All(allocations, allocation => Assert.True(allocation.Disposed));
	}

	[Fact]
	public void DuplicateQueueIndexIsRejectedBeforeAllocation()
	{
		var transport = new FakeVirtIOTransport();
		var device = new VirtIODevice(transport, new FakeVirtIOInitializationWait());
		device.Reset();
		var allocator = new FakeVirtIOMemoryAllocator();

		Assert.Throws<InvalidOperationException>(() => device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), current =>
		{
			current.CreateQueue(0, allocator, new FakeVirtIOMemoryOrdering());
			Assert.Throws<InvalidOperationException>(() => current.CreateQueue(0, allocator, new FakeVirtIOMemoryOrdering()));
		}));

		Assert.Equal(3, allocator.Allocations.Count);
		Assert.Single(device.Queues);
		Assert.Equal(VirtIODeviceState.Failed, device.State);
		Assert.DoesNotContain(transport.Operations, operation => operation == "status:15");
		device.Dispose();
	}

	[Fact]
	public void UnsupportedPackedRingFeatureIsNeverAcknowledged()
	{
		var transport = new FakeVirtIOTransport();
		transport.OfferedFeatures[1] |= 1u << (int)(VirtIODevice.RingPackedFeature - 32);
		var device = new VirtIODevice(transport, new FakeVirtIOInitializationWait());
		device.Reset();

		Assert.Throws<NotSupportedException>(() => device.Initialize(CreateFeatures(VirtIODevice.Version1Feature, VirtIODevice.RingPackedFeature), _ => { }));

		Assert.All(transport.DriverFeatures, word => Assert.Equal(0u, word));
		Assert.Equal(VirtIODeviceState.Failed, device.State);
		device.Dispose();
	}

	[Fact]
	public void PublicFeatureAndQueueSnapshotsCannotMutateOwnership()
	{
		var transport = new FakeVirtIOTransport();
		var device = new VirtIODevice(transport, new FakeVirtIOInitializationWait());
		device.Reset();
		device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), current => current.CreateQueue(0, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering()));

		device.NegotiatedFeatures.Clear(VirtIODevice.Version1Feature);
		var queues = (VirtIODeviceQueue[])device.Queues;
		queues[0] = null;

		Assert.True(device.NegotiatedFeatures.IsSet(VirtIODevice.Version1Feature));
		Assert.Single(device.Queues);
		device.Dispose();
	}

	[Fact]
	public void QueueConfigurationFailureRetainsOwnershipUntilConfirmedReset()
	{
		var transport = new FakeVirtIOTransport { ThrowAfterConfigure = true };
		var device = new VirtIODevice(transport, new FakeVirtIOInitializationWait());
		device.Reset();
		var allocator = new TrackingAllocator(transport.Allocations);

		Assert.Throws<InvalidOperationException>(() => device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), current => current.CreateQueue(0, allocator, new FakeVirtIOMemoryOrdering())));

		Assert.Single(device.Queues);
		Assert.All(transport.Allocations, allocation => Assert.False(allocation.Disposed));
		Assert.Equal(VirtIODeviceState.Failed, device.State);
		transport.ThrowAfterConfigure = false;
		device.Dispose();
		Assert.All(transport.Allocations, allocation => Assert.True(allocation.Disposed));
	}

	[Fact]
	public void ExplicitQueueSizeIsValidatedAgainstDeviceMaximum()
	{
		var transport = new FakeVirtIOTransport();
		var wait = new FakeVirtIOInitializationWait();
		var device = new VirtIODevice(transport, wait, 16);
		device.Reset();
		device.Initialize(CreateFeatures(VirtIODevice.Version1Feature), current =>
			Assert.Equal(4, current.CreateQueue(0, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering(), 4).Size));
		Assert.Contains("configure:0:4", transport.Operations);
		device.Dispose();

		var invalidTransport = new FakeVirtIOTransport();
		var invalidDevice = new VirtIODevice(invalidTransport, new FakeVirtIOInitializationWait(), 16);
		invalidDevice.Reset();
		Assert.Throws<ArgumentOutOfRangeException>(() => invalidDevice.Initialize(CreateFeatures(VirtIODevice.Version1Feature), current =>
			current.CreateQueue(0, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering(), 16)));
		invalidDevice.Dispose();
	}

	private static VirtIODevice CreateInitializedDevice(FakeVirtIOTransport transport, FakeVirtIOInitializationWait wait)
	{
		var device = new VirtIODevice(transport, wait);
		device.Reset();
		return device;
	}

	private static VirtIOFeatureSet CreateFeatures(params uint[] bits)
	{
		var features = new VirtIOFeatureSet();
		foreach (var bit in bits)
			features.Set(bit);
		return features;
	}

	private sealed class TrackingAllocator : IVirtIOMemoryAllocator
	{
		private readonly FakeVirtIOMemoryAllocator inner = new FakeVirtIOMemoryAllocator();
		private readonly List<FakeVirtIOMemory> allocations;

		public TrackingAllocator(List<FakeVirtIOMemory> allocations) => this.allocations = allocations;

		public IVirtIOMemory Allocate(uint size, uint alignment)
		{
			var memory = inner.Allocate(size, alignment);
			allocations.Add((FakeVirtIOMemory)memory);
			return memory;
		}
	}

	private sealed class FakeVirtIOInitializationWait : IVirtIOInitializationWait
	{
		public bool Result { get; set; } = true;

		public bool WaitUntil(VirtIOStatusCondition condition, uint maximumIterations)
		{
			for (var iteration = 0u; iteration < maximumIterations && Result; iteration++)
				if (condition())
					return true;
			return false;
		}
	}

	private sealed class FakeVirtIOTransport : IVirtIOTransport
	{
		private readonly bool[] queueReady = new bool[8];

		public FakeVirtIOTransport()
		{
			OfferedFeatures[0] = 1u << (int)VirtIODevice.EventIndexFeature;
			OfferedFeatures[1] = 1u << (int)(VirtIODevice.Version1Feature - 32);
		}

		public uint DeviceID => 2;

		public uint VendorID => 0x1AF4;

		public uint Status { get; private set; }

		public uint[] OfferedFeatures { get; } = new uint[] { 0x20, 1u };

		public uint[] DriverFeatures { get; } = new uint[2];

		public bool ClearFeaturesOkOnRead { get; set; }

		public bool ThrowAfterConfigure { get; set; }

		public List<string> Operations { get; } = new List<string>();

		public List<FakeVirtIOMemory> Allocations { get; } = new List<FakeVirtIOMemory>();

		public uint ReadStatus()
		{
			if (ClearFeaturesOkOnRead)
				Status &= ~VirtIOStatus.FeaturesOk;
			return Status;
		}

		public void WriteStatus(uint value)
		{
			Status = value;
			Operations.Add($"status:{value}");
		}

		public uint ReadDeviceFeatures(uint selector) => selector < OfferedFeatures.Length ? OfferedFeatures[selector] : 0;

		public void WriteDriverFeatures(uint selector, uint value)
		{
			DriverFeatures[selector] = value;
			Operations.Add($"features:{selector}:{value}");
		}

		public bool TryGetQueue(ushort index, out uint maximumSize, out bool ready)
		{
			maximumSize = index == 0 ? 8u : 0u;
			ready = index < queueReady.Length && queueReady[index];
			return maximumSize != 0;
		}

		public void ConfigureQueue(ushort index, uint size, VirtIOQueueAddresses addresses)
		{
			Operations.Add($"configure:{index}:{size}");
			if (ThrowAfterConfigure)
				throw new InvalidOperationException("Injected post-write failure");
		}

		public void SetQueueReady(ushort index, bool ready)
		{
			queueReady[index] = ready;
			Operations.Add($"ready:{index}:{ready}");
		}

		public void Notify(ushort index, uint notificationData) => Operations.Add($"notify:{index}");

		public uint ReadConfigGeneration() => 0;

		public byte ReadConfig8(uint offset) => 0;

		public ushort ReadConfig16(uint offset) => 0;

		public uint ReadConfig32(uint offset) => 0;

		public ulong ReadConfig64(uint offset) => 0;

		public void WriteConfig8(uint offset, byte value) { }

		public void WriteConfig16(uint offset, ushort value) { }

		public void WriteConfig32(uint offset, uint value) { }

		public uint ReadInterruptStatus() => 0;

		public void AcknowledgeInterrupt(uint handledMask) { }

		public void Reset()
		{
			Status = 0;
			Array.Clear(queueReady, 0, queueReady.Length);
			Operations.Add("reset");
		}

		public bool TryDispose(out string error)
		{
			error = null;
			Reset();
			return true;
		}
	}
}
