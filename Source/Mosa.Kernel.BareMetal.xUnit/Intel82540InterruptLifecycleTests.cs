// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.Intel;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.PCI;
using Mosa.DeviceSystem.Services;
using Mosa.Runtime;
using Xunit;

namespace Mosa.DeviceSystem.Misc
{
	public readonly struct ConstrainedPointer
	{
		public Pointer Address { get; }
		public uint Size { get; }

		public ConstrainedPointer(Pointer address, uint size)
		{
			Address = address;
			Size = size;
		}

		public uint Read32(uint offset) => Address.Load32(offset);

		public void Write32(uint offset, uint value)
		{
			if (Writes != null)
				Writes.Add((offset, value));

			Address.Store32(offset, value);
		}

		[ThreadStatic] internal static List<(uint Offset, uint Value)> Writes;
	}
}

namespace Mosa.Runtime
{
	public static class Internal
	{
		public static void MemorySet(Pointer pointer, byte value, uint size)
		{
			for (uint index = 0; index < size; index++)
				pointer.Store8(index, value);
		}
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class Intel82540InterruptLifecycleTests
	{
		[Fact]
		public void DriverKeepsInterruptsMaskedUntilRegistrationAndMasksOnStop()
		{
			Pointer.Memory = new byte[0x30000];
			HAL.NextDmaAddress = 0x10000;
			ConstrainedPointer.Writes = new List<(uint Offset, uint Value)>();
			var configuration = new PCIDeviceConfiguration("test", null, 0, 0, 0);
			configuration.BaseAddresses[0] = new BaseAddress(AddressType.Memory, new Pointer(1), 0x6000, false);
			var device = new Device { Configuration = configuration };
			device.Resources.AddressRegions.Add(0);
			device.Resources.Memory = new ConstrainedPointer(new Pointer(0), 0x6000);
			device.Resources.IRQ = 11;
			var driver = new IntelEthernetController82540EM { Device = device };
			var dispatch = new InterruptDispatch(16);
			device.DeviceDriver = driver;

			driver.Initialize();
			driver.Probe();
			driver.Start();

			Assert.Equal(DeviceStatus.Online, device.Status);
			Assert.DoesNotContain(ConstrainedPointer.Writes, write => write.Offset == 0xD0);
			Assert.Contains((0xD8u, uint.MaxValue), ConstrainedPointer.Writes);

			dispatch.AddStarted(11, device);

			Assert.Contains((0xD0u, 0x81u), ConstrainedPointer.Writes);

			var packet = new byte[] { 1, 2, 3 };
			for (var index = 0; index < 16; index++)
				Assert.True(driver.SendPacket(packet));

			Assert.False(driver.SendPacket(packet));
			var inFlightField = typeof(IntelEthernetController82540EM).GetField("transmitInFlight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			var inFlight = Assert.IsType<bool[]>(inFlightField.GetValue(driver));
			new Pointer(0x10100).Store8(12, 1);
			new Pointer(0).Store32(0xC0, 1);

			dispatch.ProcessTopHalf(11);
			Assert.True(inFlight[0]);
			dispatch.ProcessDeferred(11);
			Assert.False(inFlight[0]);
			Assert.True(driver.SendPacket(packet));

			driver.Stop();
			Assert.Equal(DeviceStatus.Offline, device.Status);
			Assert.Equal(0xD8u, ConstrainedPointer.Writes[^3].Offset);
			Assert.Equal(uint.MaxValue, ConstrainedPointer.Writes[^3].Value);
			var writesAfterStop = ConstrainedPointer.Writes.Count;
			driver.OnInterruptRegistered();
			Assert.Equal(writesAfterStop, ConstrainedPointer.Writes.Count);
			ConstrainedPointer.Writes = null;
		}

		[Fact]
		public void InterruptCauseReadWaitsForStopToFinish()
		{
			var memory = new byte[0x6000];
			Pointer.Memory = memory;
			new Pointer(0).Store32(0xC0, 1);
			var device = new Device { Status = DeviceStatus.Online };
			var driver = new IntelEthernetController82540EM { Device = device };
			var field = typeof(IntelEthernetController82540EM).GetField("registers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			field.SetValue(driver, new ConstrainedPointer(new Pointer(0), 0x6000));
			using var stopping = new System.Threading.ManualResetEventSlim();
			using var release = new System.Threading.ManualResetEventSlim();
			using var interruptContended = new System.Threading.ManualResetEventSlim();
			var causeReads = 0;
			var stop = Task.Factory.StartNew(() =>
			{
				Pointer.Memory = memory;
				Pointer.ObserveWrite = (address, value, width) =>
				{
					if (address == 0xD8)
					{
						stopping.Set();
						if (!release.Wait(TimeSpan.FromSeconds(30)))
							throw new TimeoutException("Stop was not released");
					}
				};

				try { driver.Stop(); }
				finally { Pointer.ObserveWrite = null; }
			}, System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			Task<bool> interrupt = null;
			try
			{
				Assert.True(stopping.Wait(TimeSpan.FromSeconds(10)));
				interrupt = Task.Factory.StartNew(() =>
				{
					Pointer.Memory = memory;
					Pointer.TransformRead32 = (address, value) =>
					{
						if (address == 0xC0)
							System.Threading.Interlocked.Increment(ref causeReads);

						return value;
					};
					HAL.OnServicePendingShootdown = () =>
					{
						HAL.OnServicePendingShootdown = null;
						interruptContended.Set();
					};

					try { return driver.OnInterrupt(); }
					finally
					{
						HAL.OnServicePendingShootdown = null;
						Pointer.TransformRead32 = null;
					}
				}, System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

				Assert.True(interruptContended.Wait(TimeSpan.FromSeconds(10)));
				Assert.False(interrupt.IsCompleted);
				Assert.Equal(0, System.Threading.Interlocked.CompareExchange(ref causeReads, 0, 0));
			}
			finally
			{
				release.Set();
				var workers = interrupt == null ? new Task[] { stop } : new Task[] { stop, interrupt };
				Assert.True(Task.WaitAll(workers, TimeSpan.FromSeconds(10)));
			}

			Assert.True(interrupt.Result);
			Assert.Equal(1, causeReads);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(16)]
		[InlineData(31)]
		public void UnsupportedIrqRemainsMasked(byte irq)
		{
			Pointer.Memory = new byte[0x30000];
			HAL.NextDmaAddress = 0x10000;
			ConstrainedPointer.Writes = new List<(uint Offset, uint Value)>();
			HAL.Messages.Clear();
			var configuration = new PCIDeviceConfiguration("test", null, 0, 0, 0);
			configuration.BaseAddresses[0] = new BaseAddress(AddressType.Memory, new Pointer(1), 0x6000, false);
			var device = new Device { Configuration = configuration };
			device.Resources.AddressRegions.Add(0);
			device.Resources.Memory = new ConstrainedPointer(new Pointer(0), 0x6000);
			device.Resources.IRQ = irq;
			var driver = new IntelEthernetController82540EM { Device = device };

			driver.Initialize();
			driver.Probe();
			driver.Start();
			driver.OnInterruptRegistered();

			Assert.Equal(DeviceStatus.Online, device.Status);
			Assert.DoesNotContain(ConstrainedPointer.Writes, write => write.Offset == 0xD0);
			Assert.Equal("Intel82540EM: unsupported IRQ; interrupts remain masked", Assert.Single(HAL.Messages));
			ConstrainedPointer.Writes = null;
		}
	}
}
