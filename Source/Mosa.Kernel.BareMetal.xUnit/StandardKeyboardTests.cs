// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ISA;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Xunit;

namespace Mosa.DeviceSystem.Framework
{
	public enum DeviceStatus { Available, Online, NotFound, Error, Offline }

	public abstract class BaseDeviceConfiguration { }

	public sealed class Device
	{
		public string Name;
		public ulong ComponentID;
		public DeviceStatus Status;
		public HardwareResources Resources = new();
		public BaseDeviceConfiguration Configuration;
		public BaseDeviceDriver DeviceDriver;
		public Device Parent;
	}

	public abstract class BaseDeviceDriver
	{
		public Device Device;
		protected readonly object DriverLock = new();
		public abstract void Initialize();
		public virtual void Probe() { }
		public virtual void Start() { }
		public virtual void Stop() { }
		public virtual void OnInterruptRegistered() { }
		public virtual bool OnInterrupt() => false;
		public virtual void OnDeferredInterrupt() { }
	}
}

namespace Mosa.DeviceSystem.Keyboard
{
	public interface IKeyboardDevice
	{
		byte GetScanCode(bool blocking = false);
	}
}

namespace Mosa.DeviceSystem.HardwareAbstraction
{
	public interface IFakeIOPorts
	{
		byte Read8(byte region, ushort offset);
		ushort Read16(byte region, ushort offset);
		void Write8(byte region, ushort offset, byte value);
		void Write16(byte region, ushort offset, ushort value);
	}

	public sealed class IOPortRegion
	{
		public ushort BaseIOPort = 0x1F0;
	}

	public sealed class HardwareResources
	{
		public IFakeIOPorts Ports;
		public List<IOPortRegion> IOPortRegions { get; } = new() { new(), new() };
		public List<int> AddressRegions { get; } = new();
		public Mosa.DeviceSystem.Misc.ConstrainedPointer Memory;
		public byte IRQ;
		public IOPortReadWrite GetIOPortReadWrite(byte index, ushort offset) => new(index, offset, Ports);
		public IOPortRead GetIOPortRead(byte index, ushort offset) => new(index, offset, Ports);
		public IOPortWrite GetIOPortWrite(byte index, ushort offset) => new(index, offset, Ports);
		public Mosa.DeviceSystem.Misc.ConstrainedPointer GetMemory(byte region) => Memory;
	}

	public sealed class IOPortReadWrite(byte index, ushort offset, IFakeIOPorts ports)
	{
		public byte Read8() => ports != null ? ports.Read8(index, offset) : index == 1 ? HAL.ReadStatus() : HAL.ReadData();
		public ushort Read16() => ports.Read16(index, offset);
		public uint Read32() => throw new NotSupportedException();
		public void Write8(byte value)
		{
			if (ports != null)
				ports.Write8(index, offset, value);
			else
				HAL.Writes.Add((index, value));
		}
		public void Write16(ushort value) => ports.Write16(index, offset, value);
		public void Write32(uint value) => throw new NotSupportedException();
	}

	public sealed class IOPortRead(byte index, ushort offset, IFakeIOPorts ports)
	{
		public byte Read8() => ports != null ? ports.Read8(index, offset) : HAL.ReadStatus();
	}

	public sealed class IOPortWrite(byte index, ushort offset, IFakeIOPorts ports)
	{
		public void Write8(byte value) => ports.Write8(index, offset, value);
	}

	public static class HAL
	{
		public static readonly Queue<byte> Data = new();
		[ThreadStatic] private static List<string> messages;
		public static List<string> Messages => messages ??= new List<string>();
		public static readonly List<(byte Index, byte Value)> Writes = new();
		public static Action OnYield;
		public static int Reads;
		public static bool MouseData;
		[ThreadStatic] public static uint InterruptState;
		[ThreadStatic] public static uint NextDmaAddress;
		[ThreadStatic] public static Action OnServicePendingShootdown;
		public static Mosa.DeviceSystem.Misc.ConstrainedPointer AllocateDmaMemory(uint size, uint alignment)
		{
			var address = NextDmaAddress;
			NextDmaAddress += size;
			return new Mosa.DeviceSystem.Misc.ConstrainedPointer(new Mosa.Runtime.Pointer(address), size);
		}

		public static byte ReadStatus() => Data.Count == 0 ? (byte)0 : MouseData ? (byte)0x21 : (byte)1;
		public static uint SaveAndDisableInterrupts()
		{
			var state = InterruptState;
			InterruptState = 0;
			return state;
		}
		public static void RestoreInterrupts(uint state) => InterruptState = state;
		public static void ServicePendingShootdown() => OnServicePendingShootdown?.Invoke();
		public static byte ReadData()
		{
			Reads++;
			return Data.Dequeue();
		}
		public static void DebugWriteLine(string message) => Messages.Add(message);
		public static void Yield() => OnYield();
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class StandardKeyboardTests
	{
		private static StandardKeyboard CreateKeyboard()
		{
			HAL.Data.Clear();
			HAL.Messages.Clear();
			HAL.Reads = 0;
			HAL.MouseData = false;
			HAL.OnYield = null;
			var keyboard = new StandardKeyboard { Device = new Device() };
			keyboard.Initialize();
			return keyboard;
		}

		[Fact]
		public void InterruptReadsAvailableDataAndReturnsFirstScanCode()
		{
			var keyboard = CreateKeyboard();
			Assert.False(keyboard.OnInterrupt());
			Assert.Equal(0, HAL.Reads);
			Assert.Equal(0, keyboard.GetScanCode());
			HAL.Data.Enqueue(0x1e);
			HAL.Data.Enqueue(0x9e);
			Assert.True(keyboard.OnInterrupt());
			Assert.True(keyboard.OnInterrupt());
			Assert.Equal(2, HAL.Reads);
			Assert.Equal(0x1e, keyboard.GetScanCode());
			Assert.Equal(0x9e, keyboard.GetScanCode());
			Assert.Equal(0, keyboard.GetScanCode());
		}

		[Fact]
		public void KeyboardInterruptWaitsForControllerTransaction()
		{
			var keyboard = CreateKeyboard();
			HAL.Data.Enqueue(0x1e);
			using var started = new System.Threading.ManualResetEventSlim();
			var state = PS2ControllerLock.Enter();
			Task<bool> interrupt = null;
			try
			{
				// A dedicated thread, so a busy thread pool cannot delay the start past the timeout.
				interrupt = Task.Factory.StartNew(() =>
				{
					started.Set();
					return keyboard.OnInterrupt();
				}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

				Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
				Assert.False(interrupt.Wait(TimeSpan.FromMilliseconds(100)));
				Assert.Equal(0, HAL.Reads);
			}
			finally
			{
				PS2ControllerLock.Exit(state);
			}

			Assert.True(interrupt.Wait(TimeSpan.FromSeconds(5)));
			Assert.True(interrupt.Result);
			Assert.Equal(0x1e, keyboard.GetScanCode());
		}

		[Fact]
		public void InterruptHandlersLeaveOtherDevicesBytesInTheController()
		{
			var keyboard = CreateKeyboard();
			HAL.Data.Enqueue(0);
			for (var index = 0; index < 4; index++)
				HAL.Data.Enqueue(0xFA);
			var mouse = new StandardMouse { Device = new Device() };
			mouse.Initialize();
			mouse.SetScreenResolution(640, 480);

			Assert.False(mouse.OnInterrupt());
			HAL.Data.Enqueue(0x1e);
			Assert.False(mouse.OnInterrupt());
			Assert.True(keyboard.OnInterrupt());
			Assert.Equal(0x1e, keyboard.GetScanCode());

			HAL.MouseData = true;
			HAL.Data.Enqueue(0x09);
			HAL.Data.Enqueue(10);
			HAL.Data.Enqueue(5);
			Assert.False(keyboard.OnInterrupt());
			Assert.True(mouse.OnInterrupt());
			Assert.False(keyboard.OnInterrupt());
			Assert.True(mouse.OnInterrupt());
			Assert.False(keyboard.OnInterrupt());
			Assert.True(mouse.OnInterrupt());
			mouse.OnDeferredInterrupt();
			Assert.Equal(330u, mouse.X);
			Assert.Equal(235u, mouse.Y);
			Assert.Equal(Mosa.DeviceSystem.Mouse.MouseState.Left, mouse.State);
			Assert.Equal(0, keyboard.GetScanCode());
			Assert.Empty(HAL.Data);
		}

		[Fact]
		public void BlockingReadYieldsUntilAnInterruptPublishesData()
		{
			var keyboard = CreateKeyboard();
			var yields = 0;
			HAL.OnYield = () =>
			{
				yields++;
				HAL.Data.Enqueue(0x42);
				keyboard.OnInterrupt();
			};
			Assert.Equal(0x42, keyboard.GetScanCode(true));
			Assert.Equal(1, yields);
		}

		[Fact]
		public void OverflowReadsHardwareDropsNewByteAndReportsIt()
		{
			var keyboard = CreateKeyboard();
			for (var index = 0; index < 256; index++)
			{
				HAL.Data.Enqueue((byte)index);
				keyboard.OnInterrupt();
			}
			Assert.Equal(256, HAL.Reads);
			Assert.Equal(1u, keyboard.DroppedScanCodeCount);
			Assert.Empty(HAL.Messages);
			keyboard.OnDeferredInterrupt();
			Assert.Equal("StandardKeyboard: scan code queue full", Assert.Single(HAL.Messages));
			keyboard.OnDeferredInterrupt();
			Assert.Single(HAL.Messages);
			for (var index = 0; index < 255; index++)
				Assert.Equal((byte)index, keyboard.GetScanCode());
			Assert.Equal(0, keyboard.GetScanCode());
		}

		[Fact]
		public void MouseAcceptsPacketsAfterInitializationConsumesAcknowledgements()
		{
			HAL.Data.Clear();
			HAL.Writes.Clear();
			HAL.Data.Enqueue(0);
			HAL.Data.Enqueue(0xFA);
			HAL.Data.Enqueue(0xFA);
			HAL.Data.Enqueue(0xFA);
			HAL.Data.Enqueue(0xFA);
			var mouse = new StandardMouse { Device = new Device() };
			mouse.Initialize();
			HAL.MouseData = true;
			Assert.Equal(new (byte, byte)[] { (1, 0xD4), (0, 0xF3), (1, 0xD4), (0, 200) }, HAL.Writes.TakeLast(4));
			mouse.SetScreenResolution(640, 480);
			HAL.Data.Enqueue(0x09);
			HAL.Data.Enqueue(10);
			HAL.Data.Enqueue(5);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			Assert.Equal(320u, mouse.X);
			Assert.Equal(240u, mouse.Y);
			Assert.Equal(Mosa.DeviceSystem.Mouse.MouseState.None, mouse.State);
			mouse.OnDeferredInterrupt();
			Assert.Equal(330u, mouse.X);
			Assert.Equal(235u, mouse.Y);
			Assert.Equal(Mosa.DeviceSystem.Mouse.MouseState.Left, mouse.State);

			HAL.Data.Enqueue(0x38);
			HAL.Data.Enqueue(0xFF);
			HAL.Data.Enqueue(0x38);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnDeferredInterrupt();
			Assert.Equal(329u, mouse.X);
			Assert.Equal(435u, mouse.Y);

			HAL.Data.Enqueue(0x08);
			HAL.Data.Enqueue(200);
			HAL.Data.Enqueue(0);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnDeferredInterrupt();
			Assert.Equal(329u, mouse.X);
			mouse.OnInterrupt();
			mouse.OnDeferredInterrupt();
			Assert.Equal(529u, mouse.X);
			Assert.Empty(HAL.Data);
		}

		[Fact]
		public void MouseDropsWholePacketsOnOverflowAndResumesAfterDrain()
		{
			HAL.Data.Clear();
			HAL.Messages.Clear();
			HAL.Writes.Clear();
			HAL.Data.Enqueue(0);
			for (var index = 0; index < 4; index++)
				HAL.Data.Enqueue(0xFA);
			var mouse = new StandardMouse { Device = new Device() };
			mouse.Initialize();
			HAL.MouseData = true;
			mouse.SetScreenResolution(2000, 1000);
			for (var index = 0; index < 256; index++)
			{
				HAL.Data.Enqueue(0x08);
				HAL.Data.Enqueue(1);
				HAL.Data.Enqueue(0);
				mouse.OnInterrupt();
				mouse.OnInterrupt();
				mouse.OnInterrupt();
			}
			Assert.Equal(1000u, mouse.X);
			Assert.Equal(1u, mouse.DroppedPacketCount);
			Assert.Empty(HAL.Messages);
			mouse.OnDeferredInterrupt();
			Assert.Equal(1255u, mouse.X);
			Assert.Equal("StandardMouse: packet queue full", Assert.Single(HAL.Messages));
			HAL.Data.Enqueue(0x08);
			HAL.Data.Enqueue(2);
			HAL.Data.Enqueue(0);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnDeferredInterrupt();
			Assert.Equal(1257u, mouse.X);
			Assert.Single(HAL.Messages);
		}

		[Fact]
		public void MouseOverflowRetainsLatestButtonStateWithoutApplyingDroppedMotion()
		{
			HAL.Data.Clear();
			HAL.Messages.Clear();
			HAL.Writes.Clear();
			HAL.Data.Enqueue(0);
			for (var index = 0; index < 4; index++)
				HAL.Data.Enqueue(0xFA);
			var mouse = new StandardMouse { Device = new Device() };
			mouse.Initialize();
			HAL.MouseData = true;
			mouse.SetScreenResolution(2000, 1000);

			for (var index = 0; index < 255; index++)
			{
				HAL.Data.Enqueue(0x09);
				HAL.Data.Enqueue(1);
				HAL.Data.Enqueue(0);
				mouse.OnInterrupt();
				mouse.OnInterrupt();
				mouse.OnInterrupt();
			}

			HAL.Data.Enqueue(0x08);
			HAL.Data.Enqueue(10);
			HAL.Data.Enqueue(0);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnDeferredInterrupt();
			Assert.Equal(1u, mouse.DroppedPacketCount);
			Assert.Equal(1255u, mouse.X);
			Assert.Equal(Mosa.DeviceSystem.Mouse.MouseState.None, mouse.State);
			Assert.Equal("StandardMouse: packet queue full", Assert.Single(HAL.Messages));

			HAL.Data.Enqueue(0x0A);
			HAL.Data.Enqueue(2);
			HAL.Data.Enqueue(0);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnDeferredInterrupt();
			Assert.Equal(1257u, mouse.X);
			Assert.Equal(Mosa.DeviceSystem.Mouse.MouseState.Right, mouse.State);
		}

		[Fact]
		public void KeyboardInterruptCaptureDoesNotAllocateEvenWhenQueueIsFull()
		{
			var keyboard = CreateKeyboard();
			HAL.Data.Enqueue(0x1e);
			keyboard.OnInterrupt();
			Assert.Equal(0x1e, keyboard.GetScanCode());

			for (var index = 0; index < 256; index++)
				HAL.Data.Enqueue(0x1e);

			var before = System.GC.GetAllocatedBytesForCurrentThread();
			for (var index = 0; index < 256; index++)
				keyboard.OnInterrupt();
			var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(1u, keyboard.DroppedScanCodeCount);
			Assert.Empty(HAL.Messages);
		}

		[Fact]
		public void MouseInterruptCaptureDoesNotAllocateEvenWhenQueueIsFull()
		{
			HAL.Data.Clear();
			HAL.Messages.Clear();
			HAL.Writes.Clear();
			HAL.Data.Enqueue(0);
			for (var index = 0; index < 4; index++)
				HAL.Data.Enqueue(0xFA);
			var mouse = new StandardMouse { Device = new Device() };
			mouse.Initialize();
			HAL.MouseData = true;
			HAL.Data.Enqueue(0x08);
			HAL.Data.Enqueue(0);
			HAL.Data.Enqueue(0);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnDeferredInterrupt();

			for (var index = 0; index < 256; index++)
			{
				HAL.Data.Enqueue(0x08);
				HAL.Data.Enqueue(1);
				HAL.Data.Enqueue(0);
			}

			var before = System.GC.GetAllocatedBytesForCurrentThread();
			for (var index = 0; index < 256 * 3; index++)
				mouse.OnInterrupt();
			var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(1u, mouse.DroppedPacketCount);
			Assert.Empty(HAL.Messages);
		}
	}
}
