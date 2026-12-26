// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceDriver.VirtIO.Devices;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Adapts HAL DMA allocations to the transport-neutral VirtIO memory contract.
/// </summary>
public sealed class VirtIOHalMemoryAllocator : IVirtIOMemoryAllocator
{
	private readonly BaseHardwareAbstraction hal;

	public VirtIOHalMemoryAllocator(BaseHardwareAbstraction hal)
	{
		this.hal = hal ?? throw new ArgumentNullException(nameof(hal));
	}

	internal bool Uses(BaseHardwareAbstraction other) => ReferenceEquals(hal, other);

	public IVirtIOMemory Allocate(uint size, uint alignment)
	{
		if (size == 0)
			throw new ArgumentOutOfRangeException(nameof(size));
		if (alignment == 0 || (alignment & (alignment - 1)) != 0)
			throw new ArgumentOutOfRangeException(nameof(alignment));
		var buffer = hal.AllocateDmaBuffer(size, alignment);
		if (buffer == null)
			throw new InvalidOperationException("HAL returned no DMA buffer");
		var memory = new VirtIODmaMemory(buffer, this);
		try
		{
			if (buffer.IsDisposed)
				throw new InvalidOperationException("HAL returned an already-disposed DMA buffer");
			if (buffer.Size < size || buffer.Alignment < alignment ||
				(buffer.DeviceAddress & (alignment - 1)) != 0 || (buffer.Cpu.Address.ToUInt64() & (alignment - 1)) != 0)
				throw new InvalidOperationException("HAL returned a DMA buffer that does not satisfy the request");
			return memory;
		}
		catch (Exception exception)
		{
			try
			{
				memory.Dispose();
			}
			catch (Exception cleanupException)
			{
				throw new VirtIOHalMemoryAllocationException("DMA allocation validation failed and cleanup also failed; retry Dispose on Memory", memory, exception, cleanupException);
			}
			throw;
		}
	}
}

/// <summary>
/// Reports simultaneous allocation-validation and cleanup failure while retaining
/// the owned memory so the caller can retry disposal.
/// </summary>
public sealed class VirtIOHalMemoryAllocationException : Exception
{
	public VirtIOHalMemoryAllocationException(string message, IVirtIOMemory memory, Exception validationError, Exception cleanupError)
		: base(message, cleanupError)
	{
		Memory = memory ?? throw new ArgumentNullException(nameof(memory));
		ValidationError = validationError;
		CleanupError = cleanupError;
	}

	public IVirtIOMemory Memory { get; }

	public Exception ValidationError { get; }

	public Exception CleanupError { get; }
}

/// <summary>
/// Bounded VirtIO access to an owned HAL DMA buffer.
/// </summary>
public sealed class VirtIODmaMemory : IVirtIOMemory, IVirtIOFrameBufferMemory
{
	private readonly DmaBuffer buffer;
	private readonly VirtIOHalMemoryAllocator owner;
	private readonly object sync = new object();
	private int disposeState;

	internal VirtIODmaMemory(DmaBuffer buffer, VirtIOHalMemoryAllocator owner)
	{
		this.buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
		this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
	}

	public ulong DeviceAddress => buffer.DeviceAddress;

	public uint Size => buffer.Size;

	public uint Alignment => buffer.Alignment;

	internal DmaBuffer Buffer => buffer;

	public ConstrainedPointer Cpu
	{
		get
		{
			lock (sync)
			{
				ThrowIfDisposed();
				return buffer.Cpu;
			}
		}
	}

	public byte Read8(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			return buffer.Read8(offset);
		}
	}

	public ushort Read16(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			return buffer.Read16(offset);
		}
	}

	public uint Read32(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			return buffer.Read32(offset);
		}
	}

	public ulong Read64(uint offset)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			return buffer.Read64(offset);
		}
	}

	public void Write8(uint offset, byte value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			buffer.Write8(offset, value);
		}
	}

	public void Write16(uint offset, ushort value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			buffer.Write16(offset, value);
		}
	}

	public void Write32(uint offset, uint value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			buffer.Write32(offset, value);
		}
	}

	public void Write64(uint offset, ulong value)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			buffer.Write64(offset, value);
		}
	}

	public void Clear()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			buffer.Clear();
		}
	}

	public void Dispose()
	{
		lock (sync)
		{
			// State 1 is reentrant/in progress, 2 is complete, and 3 is a
			// failed release. Every nonzero state blocks memory access.
			if (disposeState == 1 || disposeState == 2)
				return;
			disposeState = 1;
			try
			{
				buffer.Dispose();
				disposeState = 2;
			}
			catch
			{
				disposeState = 3;
				throw;
			}
		}
	}

	internal void Synchronize(VirtIOHalMemoryOrdering ordering, BaseHardwareAbstraction hal, DmaDirection direction)
	{
		if (!owner.Uses(hal))
			throw new ArgumentException("DMA buffer belongs to a different HAL instance", nameof(ordering));
		lock (sync)
		{
			ThrowIfDisposed();
			hal.SynchronizeDma(buffer, direction);
		}
	}

	private void ThrowIfDisposed()
	{
		if (disposeState != 0 || buffer.IsDisposed)
			throw new ObjectDisposedException(nameof(VirtIODmaMemory));
	}
}
