// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.HardwareAbstraction;

public enum DmaDirection : byte
{
	ToDevice,
	FromDevice,
	Bidirectional
}

/// <summary>
/// Owns a contiguous DMA allocation and distinguishes CPU and device addresses.
/// </summary>
public sealed class DmaBuffer : IDisposable
{
	private readonly object sync = new object();
	private Action release;
	private int disposeState;

	/// <summary>
	/// Raw mapping metadata for platform owners. Use this buffer's bounded methods
	/// for DMA access; the raw pointer does not independently enforce lifetime.
	/// </summary>
	public ConstrainedPointer Cpu { get; }

	public ulong DeviceAddress { get; }

	public uint Size { get; }

	public uint Alignment { get; }

	public uint MappedSize { get; }

	public bool IsDisposed { get { lock (sync) return disposeState != 0; } }

	/// <param name="release">
	/// Releases the allocation. A callback must either return after releasing or
	/// throw before releasing; throwing after release violates the retry contract.
	/// </param>
	public DmaBuffer(ConstrainedPointer cpu, ulong deviceAddress, uint size, uint alignment, uint mappedSize, Action release = null)
	{
		if (size == 0)
			throw new ArgumentOutOfRangeException(nameof(size));
		if (alignment == 0 || (alignment & (alignment - 1)) != 0)
			throw new ArgumentOutOfRangeException(nameof(alignment));
		if (mappedSize < size)
			throw new ArgumentOutOfRangeException(nameof(mappedSize));
		if (cpu.Address.IsNull || cpu.Size < mappedSize)
			throw new ArgumentException("DMA CPU mapping is null or smaller than its mapped extent", nameof(cpu));
		var pointerLimit = DeviceAddressRange.GetPointerLimit(Pointer.Size);
		if (!DeviceAddressRange.TryValidate(deviceAddress, size, ulong.MaxValue, out _) ||
			!DeviceAddressRange.TryValidate(cpu.Address.ToUInt64(), mappedSize, pointerLimit, out _))
			throw new ArgumentOutOfRangeException(nameof(size), "DMA address range overflows");
		if ((deviceAddress & (alignment - 1)) != 0 || (cpu.Address.ToUInt64() & (alignment - 1)) != 0)
			throw new ArgumentException("DMA addresses do not satisfy the requested alignment", nameof(alignment));

		Cpu = cpu;
		DeviceAddress = deviceAddress;
		Size = size;
		Alignment = alignment;
		MappedSize = mappedSize;
		this.release = release;
	}

	public ulong GetDeviceAddress(uint offset, uint length)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			CheckRange(offset, length);
			if (DeviceAddress > ulong.MaxValue - offset)
				throw new ArgumentOutOfRangeException(nameof(offset));
			var address = DeviceAddress + offset;
			if (length != 0 && address > ulong.MaxValue - (length - 1))
				throw new ArgumentOutOfRangeException(nameof(offset));
			return address;
		}
	}

	public byte Read8(uint offset) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 1); return Cpu.Read8(offset); } }

	public ushort Read16(uint offset) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 2); return Cpu.Read16(offset); } }

	public uint Read32(uint offset) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 4); return Cpu.Read32(offset); } }

	public ulong Read64(uint offset) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 8); return Cpu.Read64(offset); } }

	public void Write8(uint offset, byte value) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 1); Cpu.Write8(offset, value); } }

	public void Write16(uint offset, ushort value) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 2); Cpu.Write16(offset, value); } }

	public void Write32(uint offset, uint value) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 4); Cpu.Write32(offset, value); } }

	public void Write64(uint offset, ulong value) { lock (sync) { ThrowIfDisposed(); CheckRange(offset, 8); Cpu.Write64(offset, value); } }

	public void Clear()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			for (var offset = 0u; offset < Size; offset++)
				Cpu.Write8(offset, 0);
		}
	}

	public void Dispose()
	{
		lock (sync)
		{
			// State 1 is in progress/reentrant, 2 is complete, and 3 is a
			// failed release. All nonzero states block new memory access.
			if (disposeState == 1 || disposeState == 2)
				return;
			disposeState = 1;
			try
			{
				// A release callback must be atomic from the caller's perspective:
				// returning means released; throwing means not released and retryable.
				release?.Invoke();
				release = null;
				disposeState = 2;
			}
			catch
			{
				disposeState = 3;
				throw;
			}
		}
	}

	private void CheckRange(uint offset, uint width)
	{
		if (offset > Size || width > Size - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
	}

	private void ThrowIfDisposed()
	{
		if (IsDisposed)
			throw new ObjectDisposedException(nameof(DmaBuffer));
	}
}
