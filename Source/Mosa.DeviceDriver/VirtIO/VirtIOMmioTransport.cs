// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Modern VirtIO-MMIO version 2 transport.
/// </summary>
public sealed class VirtIOMmioTransport : IVirtIOTransport
{
	private readonly IVirtIOMmioRegisters registers;
	private readonly IVirtIOInitializationWait wait;
	private readonly uint resetWaitIterations;
	private readonly object sync = new object();
	private ushort queueSelect;
	private bool queueSelected;
	private bool disposed;

	private VirtIOMmioTransport(IVirtIOMmioRegisters registers, uint deviceID, uint vendorID, IVirtIOInitializationWait wait = null, uint resetWaitIterations = 100000)
	{
		this.registers = registers;
		this.wait = wait;
		this.resetWaitIterations = resetWaitIterations;
		DeviceID = deviceID;
		VendorID = vendorID;
	}

	public uint DeviceID { get; }

	public uint VendorID { get; }

	public static bool TryCreate(IVirtIOMmioRegisters registers, out VirtIOMmioTransport transport, out string error)
		=> TryCreate(registers, null, 100000, out transport, out error);

	public static bool TryCreate(IVirtIOMmioRegisters registers, IVirtIOInitializationWait wait, uint resetWaitIterations, out VirtIOMmioTransport transport, out string error)
	{
		transport = null;
		error = null;
		if (registers == null)
			throw new ArgumentNullException(nameof(registers));
		if (resetWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(resetWaitIterations));
		if (registers.Size < VirtIOMmioRegisters.Config)
		{
			error = "MMIO region is too small";
			return false;
		}
		if (registers.Read32(VirtIOMmioRegisters.MagicValue) != VirtIOMmioRegisters.Magic)
		{
			error = "Invalid VirtIO-MMIO magic value";
			return false;
		}
		if (registers.Read32(VirtIOMmioRegisters.Version) != VirtIOMmioRegisters.ModernVersion)
		{
			error = "Only modern VirtIO-MMIO version 2 is supported";
			return false;
		}

		var deviceID = registers.Read32(VirtIOMmioRegisters.DeviceID);
		if (deviceID == 0)
			return false; // Placeholder: ignore without reporting an error.
		transport = new VirtIOMmioTransport(registers, deviceID, registers.Read32(VirtIOMmioRegisters.VendorID), wait, resetWaitIterations);
		return true;
	}

	public uint ReadStatus()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			return registers.Read32(VirtIOMmioRegisters.Status);
		}
	}

	public void WriteStatus(uint value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			registers.Write32(VirtIOMmioRegisters.Status, value);
		}
	}

	public uint ReadDeviceFeatures(uint selector)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			registers.Write32(VirtIOMmioRegisters.DeviceFeaturesSelect, selector);
			return registers.Read32(VirtIOMmioRegisters.DeviceFeatures);
		}
	}

	public void WriteDriverFeatures(uint selector, uint value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			registers.Write32(VirtIOMmioRegisters.DriverFeaturesSelect, selector);
			registers.Write32(VirtIOMmioRegisters.DriverFeatures, value);
		}
	}

	public bool TryGetQueue(ushort index, out uint maximumSize, out bool ready)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			SelectQueue(index);
			maximumSize = registers.Read32(VirtIOMmioRegisters.QueueSizeMax);
			ready = registers.Read32(VirtIOMmioRegisters.QueueReady) != 0;
			return maximumSize != 0;
		}
	}

	public void ConfigureQueue(ushort index, uint size, VirtIOQueueAddresses addresses)
	{
		if (!VirtIOQueueLayout.IsValidSize(size))
			throw new ArgumentOutOfRangeException(nameof(size));
		if ((addresses.Descriptor & (VirtIOQueueLayout.DescriptorAlignment - 1)) != 0 ||
			(addresses.Available & (VirtIOQueueLayout.AvailableAlignment - 1)) != 0 ||
			(addresses.Used & (VirtIOQueueLayout.UsedAlignment - 1)) != 0)
			throw new ArgumentException("Virtqueue address is not correctly aligned", nameof(addresses));

		lock (sync)
		{
			ThrowIfDisposed();
			SelectQueue(index);
			if (registers.Read32(VirtIOMmioRegisters.QueueReady) != 0)
				throw new InvalidOperationException("Cannot reconfigure a ready virtqueue");
			if (size > registers.Read32(VirtIOMmioRegisters.QueueSizeMax))
				throw new ArgumentOutOfRangeException(nameof(size));

			registers.Write32(VirtIOMmioRegisters.QueueSize, size);
			WriteAddress(VirtIOMmioRegisters.QueueDescriptorLow, VirtIOMmioRegisters.QueueDescriptorHigh, addresses.Descriptor);
			WriteAddress(VirtIOMmioRegisters.QueueDriverLow, VirtIOMmioRegisters.QueueDriverHigh, addresses.Available);
			WriteAddress(VirtIOMmioRegisters.QueueDeviceLow, VirtIOMmioRegisters.QueueDeviceHigh, addresses.Used);
		}
	}

	public void SetQueueReady(ushort index, bool ready)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			SelectQueue(index);
			registers.Write32(VirtIOMmioRegisters.QueueReady, ready ? 1u : 0u);
			if ((registers.Read32(VirtIOMmioRegisters.QueueReady) != 0) != ready)
				throw new InvalidOperationException("Virtqueue ready state was not accepted");
		}
	}

	/// <summary>
	/// Sends a baseline notification. Notification-data mode is not negotiated by this transport.
	/// </summary>
	public void Notify(ushort index, uint notificationData)
	{
		if (notificationData != 0)
			throw new NotSupportedException("VirtIO notification-data mode is not supported");
		lock (sync)
		{
			ThrowIfDisposed();
			registers.Write32(VirtIOMmioRegisters.QueueNotify, index);
		}
	}

	public uint ReadConfigGeneration()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			return registers.Read32(VirtIOMmioRegisters.ConfigGeneration);
		}
	}

	public byte ReadConfig8(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ValidateConfig(offset, 1, 1);
			return registers.ReadConfig8(offset);
		}
	}

	public ushort ReadConfig16(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ValidateConfig(offset, 2, 2);
			return registers.ReadConfig16(offset);
		}
	}

	public uint ReadConfig32(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ValidateConfig(offset, 4, 4);
			return registers.ReadConfig32(offset);
		}
	}

	public ulong ReadConfig64(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ValidateConfig(offset, 8, 4);
			return registers.ReadConfig32(offset) | (ulong)registers.ReadConfig32(offset + 4) << 32;
		}
	}

	public void WriteConfig8(uint offset, byte value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ValidateConfig(offset, 1, 1);
			registers.WriteConfig8(offset, value);
		}
	}

	public void WriteConfig16(uint offset, ushort value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ValidateConfig(offset, 2, 2);
			registers.WriteConfig16(offset, value);
		}
	}

	public void WriteConfig32(uint offset, uint value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ValidateConfig(offset, 4, 4);
			registers.WriteConfig32(offset, value);
		}
	}

	public uint ReadInterruptStatus()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			return registers.Read32(VirtIOMmioRegisters.InterruptStatus);
		}
	}

	public void AcknowledgeInterrupt(uint handledMask)
	{
		if ((handledMask & ~3u) != 0)
			throw new ArgumentOutOfRangeException(nameof(handledMask));
		lock (sync)
		{
			ThrowIfDisposed();
			registers.Write32(VirtIOMmioRegisters.InterruptACK, handledMask);
		}
	}

	public void Reset()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			registers.Write32(VirtIOMmioRegisters.Status, VirtIOStatus.Reset);
			queueSelected = false;
			queueSelect = 0;
		}
	}

	public bool TryDispose(out string error)
	{
		lock (sync)
		{
			error = null;
			if (disposed)
				return true;
			try
			{
				registers.Write32(VirtIOMmioRegisters.Status, VirtIOStatus.Reset);
				queueSelected = false;
				queueSelect = 0;
				if (wait != null && !wait.WaitUntil(() => registers.Read32(VirtIOMmioRegisters.Status) == VirtIOStatus.Reset, resetWaitIterations))
				{
					error = "VirtIO MMIO device reset timed out";
					return false;
				}
				disposed = true;
				return true;
			}
			catch (Exception exception)
			{
				error = exception.Message;
				return false;
			}
		}
	}

	private void ThrowIfDisposed()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIOMmioTransport));
	}

	private void SelectQueue(ushort index)
	{
		ThrowIfDisposed();
		if (queueSelected && queueSelect == index)
			return;

		registers.Write32(VirtIOMmioRegisters.QueueSelect, index);
		queueSelect = index;
		queueSelected = true;
	}

	private void ValidateConfig(uint offset, uint width, uint alignment)
	{
		if ((offset & (alignment - 1)) != 0)
			throw new ArgumentException("Configuration access is not aligned", nameof(offset));
		if (offset > registers.Size || width > registers.Size - offset || offset > uint.MaxValue - VirtIOMmioRegisters.Config || VirtIOMmioRegisters.Config + offset > registers.Size || width > registers.Size - VirtIOMmioRegisters.Config - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
	}

	private void WriteAddress(uint lowRegister, uint highRegister, ulong address)
	{
		registers.Write32(lowRegister, (uint)address);
		registers.Write32(highRegister, (uint)(address >> 32));
	}
}
