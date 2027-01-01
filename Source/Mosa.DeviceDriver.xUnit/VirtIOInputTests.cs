// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Mosa.DeviceSystem.Keyboard;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOInputTests
{
	[Fact]
	public void LinuxKeyMapHandlesCharactersModifiersAndNavigation()
	{
		Assert.Equal('a', LinuxInputKeyMap.Translate(30, false, false, false, false, false, false).Character);
		Assert.Equal('A', LinuxInputKeyMap.Translate(30, true, false, false, false, false, true).Character);
		Assert.Equal('A', LinuxInputKeyMap.Translate(30, false, true, false, false, false, false).Character);
		Assert.Equal('a', LinuxInputKeyMap.Translate(30, true, true, false, false, false, true).Character);
		Assert.Equal('!', LinuxInputKeyMap.Translate(2, true, false, false, false, false, true).Character);
		Assert.Equal('\n', LinuxInputKeyMap.Translate(28, false, false, false, false, false, false).Character);
		Assert.Equal(KeyType.PageDown, LinuxInputKeyMap.Translate(109, false, false, false, false, false, false).KeyType);
		Assert.Equal('7', LinuxInputKeyMap.Translate(71, false, false, true, false, false, false).Character);
		Assert.Null(LinuxInputKeyMap.Translate(71, false, false, false, false, false, false));
	}

	[Fact]
	public void RoleQueryUsesCapabilitiesRatherThanProductOrSlot()
	{
		var keyboard = new FakeVirtIOProtocolTransport(18, 0, 1);
		SetIDs(keyboard, 1, 1);
		SetBitmap(keyboard, VirtIOInputProtocol.EventKey, 28, 30);
		Assert.Equal(VirtIOInputRole.Keyboard, VirtIOInputProtocol.QueryRole(keyboard, out var product, out var version));
		Assert.Equal(1, product);
		Assert.Equal(1, version);

		var mouse = new FakeVirtIOProtocolTransport(18, 0, 1);
		SetIDs(mouse, 99, 7); // Role must not depend on QEMU's usual product IDs.
		SetBitmap(mouse, VirtIOInputProtocol.EventRelative, 0, 1);
		SetBitmap(mouse, VirtIOInputProtocol.EventKey, 0x110, 0x111);
		Assert.Equal(VirtIOInputRole.RelativePointer, VirtIOInputProtocol.QueryRole(mouse, out _, out _));

		var tablet = new FakeVirtIOProtocolTransport(18, 0, 1);
		SetIDs(tablet, 3, 2);
		SetBitmap(tablet, VirtIOInputProtocol.EventRelative, 0, 1);
		SetBitmap(tablet, VirtIOInputProtocol.EventKey, 0x110, 0x111);
		SetBitmap(tablet, VirtIOInputProtocol.EventAbsolute, 0, 1);
		Assert.Equal(VirtIOInputRole.Unsupported, VirtIOInputProtocol.QueryRole(tablet, out _, out _));
	}

	[Fact]
	public void RoleQueryRejectsOversizedConfigurationPayload()
	{
		var transport = new FakeVirtIOProtocolTransport(18, 0, 1);
		transport.Configuration[VirtIOInputProtocol.ConfigSize] = byte.MaxValue;
		Assert.Throws<InvalidOperationException>(() => VirtIOInputProtocol.QueryRole(transport, out _, out _));
	}

	[Fact]
	public void EventQueuePreposts64BuffersAndCompletesOutOfOrder()
	{
		var fixture = new InputFixture();
		fixture.Initialize();
		Assert.Equal(64, fixture.Device.Queues[0].Queue.OutstandingCount);
		Assert.Equal(64, fixture.Device.Queues[0].Queue.AvailableIndex);
		var firstHead = fixture.Available.Read16(4);
		var secondHead = fixture.Available.Read16(6);
		var firstBuffer = fixture.FindBuffer(firstHead);
		var secondBuffer = fixture.FindBuffer(secondHead);
		WriteEvent(firstBuffer, 1, 30, 1);
		WriteEvent(secondBuffer, 1, 30, 0);
		fixture.Complete(secondHead, 8);
		fixture.Complete(firstHead, 8);

		Assert.True(fixture.Protocol.TryPoll(out var inputEvent));
		Assert.Equal(30, inputEvent.Code);
		Assert.Equal(0, inputEvent.Value);
		Assert.True(fixture.Protocol.TryPoll(out inputEvent));
		Assert.Equal(1, inputEvent.Value);
		Assert.Equal(64, fixture.Device.Queues[0].Queue.OutstandingCount);
		Assert.Equal(66, fixture.Device.Queues[0].Queue.AvailableIndex);
		fixture.Dispose();
	}

	[Fact]
	public void EventQueueRejectsNonEightByteCompletionAndRetainsBuffers()
	{
		var fixture = new InputFixture();
		fixture.Initialize();
		var head = fixture.Available.Read16(4);
		fixture.Complete(head, 7);

		Assert.Throws<InvalidOperationException>(() => fixture.Protocol.TryPoll(out _));

		Assert.False(fixture.Device.IsActive);
		Assert.All(fixture.Allocations, allocation => Assert.False(allocation.Disposed));
		fixture.Dispose();
		Assert.All(fixture.Allocations, allocation => Assert.True(allocation.Disposed));
	}

	private sealed class InputFixture : IDisposable
	{
		private readonly FakeVirtIOMemoryAllocator allocator = new();
		private bool initialized;

		public InputFixture()
		{
			Transport = new FakeVirtIOProtocolTransport(18, 0, 1) { QueueMaximumSize = 1024 };
			Transport.OfferedFeatures[1] = 1;
			SetIDs(Transport, 1, 1);
			SetBitmap(Transport, VirtIOInputProtocol.EventKey, 28, 30);
			Wait = new FakeVirtIOProtocolWait();
			Device = new VirtIODevice(Transport, Wait, new VirtIOInputFeaturePolicy(), 16);
			Protocol = new VirtIOInputProtocol(Device, Wait, allocator, new FakeVirtIOMemoryOrdering());
		}

		public FakeVirtIOProtocolTransport Transport { get; }
		public FakeVirtIOProtocolWait Wait { get; }
		public VirtIODevice Device { get; }
		public VirtIOInputProtocol Protocol { get; }
		public System.Collections.Generic.List<FakeVirtIOMemory> Allocations => allocator.Allocations;
		public FakeVirtIOMemory Descriptors => Find(Transport.GetQueueAddresses(0).Descriptor);
		public FakeVirtIOMemory Available => Find(Transport.GetQueueAddresses(0).Available);
		public FakeVirtIOMemory Used => Find(Transport.GetQueueAddresses(0).Used);

		public FakeVirtIOMemory FindBuffer(ushort head) => Find(Descriptors.Read64((uint)head * 16));

		public void Initialize()
		{
			Protocol.Initialize();
			initialized = true;
		}

		public void Complete(ushort head, uint length)
		{
			var index = Used.Read16(2);
			Used.Write32(4 + (uint)(index % 64) * 8, head);
			Used.Write32(8 + (uint)(index % 64) * 8, length);
			Used.Write16(2, (ushort)(index + 1));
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
			throw new InvalidOperationException("Input DMA region was not found");
		}
	}

	private static void WriteEvent(FakeVirtIOMemory memory, ushort type, ushort code, int value)
	{
		memory.Write16(0, type);
		memory.Write16(2, code);
		memory.Write32(4, unchecked((uint)value));
	}

	private static void SetIDs(FakeVirtIOProtocolTransport transport, ushort product, ushort version)
	{
		transport.InputConfigurations[(VirtIOInputProtocol.SelectDeviceIDs, 0)] = new byte[8];
		Write16(transport.InputConfigurations[(VirtIOInputProtocol.SelectDeviceIDs, 0)], 4, product);
		Write16(transport.InputConfigurations[(VirtIOInputProtocol.SelectDeviceIDs, 0)], 6, version);
	}

	private static void SetBitmap(FakeVirtIOProtocolTransport transport, ushort eventType, params int[] bits)
	{
		var bitmap = new byte[VirtIOInputProtocol.MaximumPayload];
		foreach (var bit in bits)
			bitmap[bit >> 3] |= (byte)(1 << (bit & 7));
		transport.InputConfigurations[(VirtIOInputProtocol.SelectEventBits, (byte)eventType)] = bitmap;
	}

	private static void Write16(byte[] bytes, int offset, ushort value)
	{
		bytes[offset] = (byte)value;
		bytes[offset + 1] = (byte)(value >> 8);
	}
}
