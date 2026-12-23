// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ISA;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Xunit;

namespace Mosa.DeviceSystem.Framework
{
	public enum DeviceStatus { Available, Online }

	public sealed class Device
	{
		public string Name;
		public DeviceStatus Status;
		public HardwareResources Resources = new();
		public BaseDeviceDriver DeviceDriver;
	}

	public abstract class BaseDeviceDriver
	{
		public Device Device;
		public abstract void Initialize();
		public virtual void Probe() { }
		public virtual void Start() { }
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
	public sealed class HardwareResources
	{
		public IOPortReadWrite GetIOPortReadWrite(byte index, ushort offset) => new(index);
		public IOPortRead GetIOPortRead(byte index, ushort offset) => new();
	}

	public sealed class IOPortReadWrite
	{
		private readonly byte index;

		public IOPortReadWrite(byte index) => this.index = index;
		public byte Read8() => index == 1 ? (byte)1 : HAL.ReadData();
		public void Write8(byte value) => HAL.Writes.Add((index, value));
	}

	public sealed class IOPortRead
	{
		public byte Read8() => HAL.Data.Count == 0 ? (byte)0 : (byte)1;
	}

	public static class HAL
	{
		public static readonly Queue<byte> Data = new();
		public static readonly List<string> Messages = new();
		public static readonly List<(byte Index, byte Value)> Writes = new();
		public static Action OnYield;
		public static int Reads;
		[ThreadStatic] public static uint InterruptState;
		public static uint SaveAndDisableInterrupts()
		{
			var state = InterruptState;
			InterruptState = 0;
			return state;
		}
		public static void RestoreInterrupts(uint state) => InterruptState = state;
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
			HAL.OnYield = null;
			var keyboard = new StandardKeyboard { Device = new Device() };
			keyboard.Initialize();
			return keyboard;
		}

		[Fact]
		public void InterruptReadsAvailableDataAndReturnsFirstScanCode()
		{
			var keyboard = CreateKeyboard();
			Assert.True(keyboard.OnInterrupt());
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
			Assert.Equal("StandardKeyboard: scan code queue full", Assert.Single(HAL.Messages));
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
			Assert.Equal(new (byte, byte)[] { (1, 0xD4), (0, 0xF3), (1, 0xD4), (0, 200) }, HAL.Writes.TakeLast(4));
			mouse.SetScreenResolution(640, 480);
			HAL.Data.Enqueue(0x09);
			HAL.Data.Enqueue(10);
			HAL.Data.Enqueue(5);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			Assert.Equal(330u, mouse.X);
			Assert.Equal(235u, mouse.Y);
			Assert.Equal(Mosa.DeviceSystem.Mouse.MouseState.Left, mouse.State);

			HAL.Data.Enqueue(0x38);
			HAL.Data.Enqueue(0xFF);
			HAL.Data.Enqueue(0x38);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			Assert.Equal(329u, mouse.X);
			Assert.Equal(435u, mouse.Y);

			HAL.Data.Enqueue(0x08);
			HAL.Data.Enqueue(200);
			HAL.Data.Enqueue(0);
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			mouse.OnInterrupt();
			Assert.Equal(529u, mouse.X);
			Assert.Empty(HAL.Data);
		}
	}
}
