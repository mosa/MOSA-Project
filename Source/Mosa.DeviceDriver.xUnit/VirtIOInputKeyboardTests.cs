// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Keyboard;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection("Static HAL")]
public sealed class VirtIOInputKeyboardTests
{
	[Fact]
	public void SynchronizationDropClearsQueuedKeysAndStaleModifiersUntilReport()
	{
		using var fixture = new KeyboardFixture();
		fixture.Enqueue(1, 42, 1); // Left shift.
		fixture.Enqueue(1, 30, 1); // Queued 'a'.
		fixture.Enqueue(0, VirtIOInputProtocol.SynchronizationDropped, 0);
		fixture.Enqueue(1, 30, 1); // Ignored until synchronization resumes.
		fixture.Enqueue(1, 42, 1);
		fixture.Enqueue(0, VirtIOInputProtocol.SynchronizationReport, 0);
		fixture.Enqueue(1, 30, 1); // Fresh lowercase 'a'.
		fixture.Keyboard.PollEvents(fixture.TryDequeue);

		var key = fixture.Keyboard.GetKeyPressed();

		Assert.Equal('a', key.Character);
		Assert.False(fixture.Keyboard.Shift);
		Assert.Null(fixture.Keyboard.GetKeyPressed());
	}

	[Fact]
	public void LocalOverflowUsesTheSameRecoveryPath()
	{
		using var fixture = new KeyboardFixture();
		fixture.Enqueue(1, 42, 1);
		for (var index = 0; index < 64; index++)
			fixture.Enqueue(1, 30, 1);
		fixture.Enqueue(0, VirtIOInputProtocol.SynchronizationReport, 0);
		fixture.Enqueue(1, 48, 1); // Fresh 'b' after the recovered frame.
		fixture.Keyboard.PollEvents(fixture.TryDequeue);

		var key = fixture.Keyboard.GetKeyPressed();

		Assert.Equal('b', key.Character);
		Assert.False(fixture.Keyboard.Shift);
		Assert.Null(fixture.Keyboard.GetKeyPressed());
	}

	[Fact]
	public void FunctionKeysRequireSpecialKeyDelivery()
	{
		using var fixture = new KeyboardFixture();
		fixture.Enqueue(1, 59, 1); // F1.
		fixture.Keyboard.PollEvents(fixture.TryDequeue);

		Assert.Null(fixture.Keyboard.GetKeyPressed());
		fixture.Enqueue(1, 59, 1);
		fixture.Keyboard.PollEvents(fixture.TryDequeue);
		var key = fixture.Keyboard.GetKeyPressed(false, true);

		Assert.Equal(KeyType.F1, key.KeyType);
	}

	[Fact]
	public async Task BlockingReadYieldsAndCanMakeProgress()
	{
		using var fixture = new KeyboardFixture(initializeProtocol: true);
		fixture.HAL.YieldAction = () =>
		{
			fixture.Enqueue(1, 30, 1);
			fixture.Keyboard.PollEvents(fixture.TryDequeue);
		};

		var read = Task.Run(() => fixture.Keyboard.GetKeyPressed(true));
		var completed = await Task.WhenAny(read, Task.Delay(2000));
		Assert.True(completed == read, "Blocking keyboard read did not make progress");
		var key = await read;

		Assert.Equal('a', key.Character);
		Assert.True(fixture.HAL.YieldCount > 0);
	}

	private sealed class KeyboardFixture : IDisposable
	{
		private readonly Queue<VirtIOInputEvent> pending = new();
		private VirtIOInputProtocol protocol;
		private IVirtIOFrameworkRuntime runtime;
		private bool initialized;

		public KeyboardFixture(bool initializeProtocol = false)
		{
			HAL = new YieldingHardwareAbstraction();
			Mosa.DeviceSystem.HardwareAbstraction.HAL.Set(HAL);
			Keyboard = new VirtIOInputKeyboard(_ => GetProtocol(), _ => GetRuntime());
			Keyboard.Setup(new Device());
			if (initializeProtocol)
				InitializeProtocol();
		}

		public YieldingHardwareAbstraction HAL { get; }
		public VirtIOInputKeyboard Keyboard { get; }

		public void Enqueue(ushort type, ushort code, int value) => pending.Enqueue(new VirtIOInputEvent(type, code, value));

		public bool TryDequeue(out VirtIOInputEvent inputEvent)
		{
			if (pending.Count == 0)
			{
				inputEvent = default;
				return false;
			}
			inputEvent = pending.Dequeue();
			return true;
		}

		public void Dispose()
		{
			if (initialized)
				Keyboard.Stop();
			else
				protocol?.Dispose();
		}

		private VirtIOInputProtocol GetProtocol()
		{
			if (protocol != null)
				return protocol;
			var transport = new FakeVirtIOProtocolTransport(18, 0, 1) { QueueMaximumSize = 1024 };
			transport.OfferedFeatures[1] = 1;
			SetIDs(transport, 1, 1);
			SetBitmap(transport, VirtIOInputProtocol.EventKey, 28, 30, 42, 48, 59);
			var wait = new FakeVirtIOProtocolWait();
			var device = new VirtIODevice(transport, wait, new VirtIOInputFeaturePolicy(), 16);
			protocol = new VirtIOInputProtocol(device, wait, new FakeVirtIOMemoryAllocator(), new FakeVirtIOMemoryOrdering());
			return protocol;
		}

		private IVirtIOFrameworkRuntime GetRuntime() => runtime ??= new KeyboardRuntime();

		private void InitializeProtocol()
		{
			Keyboard.Initialize();
			Keyboard.Start();
			initialized = true;
			HAL.YieldAction = () =>
			{
				if (pending.Count != 0)
					Keyboard.PollEvents(TryDequeue);
			};
		}

		private static void SetIDs(FakeVirtIOProtocolTransport transport, ushort product, ushort version)
		{
			transport.InputConfigurations[(VirtIOInputProtocol.SelectDeviceIDs, 0)] = new byte[8];
			var ids = transport.InputConfigurations[(VirtIOInputProtocol.SelectDeviceIDs, 0)];
			ids[4] = (byte)product;
			ids[5] = (byte)(product >> 8);
			ids[6] = (byte)version;
			ids[7] = (byte)(version >> 8);
		}

		private static void SetBitmap(FakeVirtIOProtocolTransport transport, ushort eventType, params int[] bits)
		{
			var bitmap = new byte[VirtIOInputProtocol.MaximumPayload];
			foreach (var bit in bits)
				bitmap[bit >> 3] |= (byte)(1 << (bit & 7));
			transport.InputConfigurations[(VirtIOInputProtocol.SelectEventBits, (byte)eventType)] = bitmap;
		}
	}

	private sealed class KeyboardRuntime : IVirtIOFrameworkRuntime
	{
		public IVirtIOTransport Transport => null;
		public IVirtIOInitializationWait Wait => null;
		public IVirtIOMemoryAllocator Allocator => null;
		public IVirtIOMemoryOrdering Ordering => null;
		public IVirtIOMemory AllocateFrameBuffer(uint size, uint alignment) => throw new NotSupportedException();
		public bool TryDispose(out string error) { error = null; return true; }
	}

	private sealed class YieldingHardwareAbstraction : FakeHardwareAbstraction
	{
		public Action YieldAction { get; set; }
		public int YieldCount { get; private set; }

		public override void Yield()
		{
			YieldCount++;
			if (YieldCount > 16)
				throw new InvalidOperationException("Keyboard blocking test did not make progress");
			YieldAction?.Invoke();
		}
	}
}
