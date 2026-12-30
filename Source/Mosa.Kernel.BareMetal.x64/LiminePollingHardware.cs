// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

public enum LimineMemoryError : byte
{
	None,
	InvalidResponse,
	NoUsableRange,
	RangeTooLarge,
}

/// <summary>
/// Single-CPU Limine/HHDM services for bounded polling drivers on cache-coherent
/// targets. Non-coherent DMA and DMA remapping require platform-specific support
/// before this class can be used. Device addresses are physical; CPU pointers
/// include the HHDM offset.
/// </summary>
public sealed class LiminePollingHardware : BaseHardwareAbstraction
{
	private readonly LimineMemoryInfo memory;
	private readonly LimineDmaRange dmaRange;

	private LiminePollingHardware(LimineMemoryInfo memory, LimineDmaRange dmaRange)
	{
		this.memory = memory;
		this.dmaRange = dmaRange;
	}

	public override uint PageSize => LimineDmaRange.PageSize;

	public override PlatformArchitecture PlatformArchitecture => PlatformArchitecture.X64;

	public static bool TryCreate(ulong request, ulong heapSize, out LiminePollingHardware hardware, out Pointer heapAddress, out LimineMemoryError error)
	{
		hardware = null;
		heapAddress = Pointer.Zero;
		error = LimineMemoryError.None;
		if (!LimineMemoryInfo.TryRead(request, out var memory, out _))
		{
			error = LimineMemoryError.InvalidResponse;
			return false;
		}

		// No managed objects or exceptions may be constructed before the initial
		// GC heap is published. Select and clear raw HHDM ranges only.
		var found = false;
		ulong heapCpu = 0, dmaPhysical = 0, dmaLength = 0;
		for (var index = 0UL; index < memory.EntryCount; index++)
		{
			if (!memory.TryReadEntry(index, out var physical, out var length, out var type, out _) || type != LimineMemoryInfo.UsableMemoryType)
				continue;
			if (!LimineMemoryLayout.TrySelect(physical, length, memory.DirectMapOffset, heapSize,
				out _, out heapCpu, out dmaPhysical, out dmaLength))
				continue;
			if (dmaLength < LimineDmaRange.PageSize || dmaLength > (ulong)int.MaxValue * LimineDmaRange.PageSize)
				continue;
			found = true;
			break;
		}
		if (!found)
		{
			error = LimineMemoryError.NoUsableRange;
			return false;
		}
		if (heapSize > uint.MaxValue || dmaLength > uint.MaxValue
			|| !memory.TryGetCpuPointer(dmaPhysical, dmaLength, out var dmaCpu))
		{
			error = LimineMemoryError.RangeTooLarge;
			return false;
		}

		new Pointer(heapCpu).Clear((uint)heapSize);
		dmaCpu.Clear((uint)dmaLength);
		InitialGCMemory.Initialize(new AddressRange(heapCpu, heapSize));
		heapAddress = new Pointer(heapCpu);

		// Managed construction is safe only after InitialGCMemory.Initialize.
		hardware = new LiminePollingHardware(memory, new LimineDmaRange(dmaPhysical, dmaLength));
		return true;
	}

	public override DmaBuffer AllocateDmaBuffer(uint size, uint alignment)
	{
		if (!dmaRange.TryAllocate(size, alignment, out var physical, out var mappedSize))
			throw new InvalidOperationException("Unable to allocate contiguous DMA memory");
		try
		{
			if (!memory.TryGetCpuPointer(physical, mappedSize, out var cpu))
				throw new InvalidOperationException("DMA CPU address range overflows");
			if (!memory.ContainsUsableRange(physical, mappedSize))
				throw new InvalidOperationException("DMA frames are outside verified usable memory");
			cpu.Clear(mappedSize);
			var allocation = new LimineDmaAllocation(this, physical, mappedSize);
			return new DmaBuffer(new ConstrainedPointer(cpu, mappedSize), physical, size, alignment, mappedSize,
				allocation.ReleaseCurrent);
		}
		catch
		{
			dmaRange.Release(physical, mappedSize);
			throw;
		}
	}

	public override void SynchronizeDma(DmaBuffer buffer, DmaDirection direction)
	{
		if (buffer == null)
			throw new ArgumentNullException(nameof(buffer));
		if (buffer.IsDisposed)
			throw new ObjectDisposedException(nameof(buffer));
		if (direction != DmaDirection.ToDevice && direction != DmaDirection.FromDevice && direction != DmaDirection.Bidirectional)
			throw new ArgumentOutOfRangeException(nameof(direction));
		// This class is valid only on the explicitly selected cache-coherent,
		// non-remapped single-CPU target. This locked operation is both a compiler
		// barrier and a full CPU memory barrier on that target.
		MemoryBarrier();
	}

	public override void MemoryBarrier()
	{
		var barrier = 0;
		System.Threading.Interlocked.Exchange(ref barrier, 0);
	}

	public override ConstrainedPointer GetPhysicalMemory(Pointer address, uint size)
		=> throw new NotSupportedException("Raw physical mappings are not supported; use owned DMA buffers");

	public override ConstrainedPointer AllocateVirtualMemory(uint size, uint alignment)
		=> throw new NotSupportedException("The Limine polling path has no general virtual-memory allocator");

	public override ConstrainedPointer AllocateDmaMemory(uint size, uint alignment)
		=> throw new NotSupportedException("Legacy DMA pointers do not preserve device addresses");

	public override void DisableInterrupts() => Native.Cli();

	public override void EnableInterrupts() => throw new NotSupportedException("The Limine polling path requires interrupts to remain disabled");

	public override uint SaveAndDisableInterrupts()
	{
		Native.Cli();
		return 0;
	}

	public override void RestoreInterrupts(uint state)
	{
		if (state != 0)
			throw new NotSupportedException("The Limine polling path cannot restore enabled interrupts");
		Native.Cli();
	}

	public override void Sleep(uint milliseconds) => throw new NotSupportedException("No monotonic sleep service is available");

	public override void ProcessInterrupt(byte irq) => throw new NotSupportedException("Polling drivers do not process interrupts");

	public override Action GetProcessorPause() => PauseProcessor;

	public override void Yield() => Native.Pause();

	public override void DebugWrite(string message) => Write(message, false);

	public override void DebugWriteHex(ulong value) => WriteHex(value);

	public override void DebugWriteLine(string message) => Write(message, true);

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key, string value)
		=> DebugWriteLine($"M1 {severity} {component} {eventName} {key}={value}");

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2)
		=> DebugWriteLine($"M1 {severity} {component} {eventName} {key1}={value1} {key2}={value2}");

	public override void DebugWriteLineM1Hex(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2)
	{
		// Allocation-free: this path runs before a general managed heap is available.
		Write("M1 ", false);
		Write(severity, false);
		Put((byte)' ');
		Write(component, false);
		Put((byte)' ');
		Write(eventName, false);
		if (value1 != null)
		{
			Put((byte)' ');
			Write(key1, false);
			Put((byte)'=');
			Write(value1, false);
		}
		Put((byte)' ');
		Write(key2, false);
		Write("=0x", false);
		WriteHex(value2);
		Write(null, true);
	}

	public override void Abort(string message)
	{
		DebugWriteLine("*** HAL Abort *** " + (message ?? "Abort"));
		while (true)
			Native.Hlt();
	}

	public override byte In8(ushort address) => Native.In8(address);

	public override ushort In16(ushort address) => Native.In16(address);

	public override uint In32(ushort address) => Native.In32(address);

	public override void Out8(ushort address, byte data) => Native.Out8(address, data);

	public override void Out16(ushort address, ushort data) => Native.Out16(address, data);

	public override void Out32(ushort address, uint data) => Native.Out32(address, data);

	private void Release(ulong physical, uint mappedSize) => dmaRange.Release(physical, mappedSize);

	private static void PauseProcessor() => Native.Pause();

	private static void Write(string message, bool newLine)
	{
		if (message != null)
			foreach (var character in message)
				Put((byte)character);
		if (newLine)
		{
			Put((byte)'\r');
			Put((byte)'\n');
		}
	}

	private static void Put(byte value)
	{
		while ((Native.In8(0x3FD) & 0x20) == 0)
			Native.Pause();
		Native.Out8(0x3F8, value);
	}

	private static void WriteHex(ulong value)
	{
		var started = false;
		for (var shift = 60; shift >= 0; shift -= 4)
		{
			var digit = (byte)((value >> shift) & 0xF);
			if (!started && digit == 0 && shift != 0)
				continue;
			started = true;
			Put((byte)(digit < 10 ? '0' + digit : 'A' + digit - 10));
		}
	}

	private sealed class LimineDmaAllocation
	{
		private readonly LiminePollingHardware owner;
		private ulong physical;
		private uint mappedSize;

		public LimineDmaAllocation(LiminePollingHardware owner, ulong physical, uint mappedSize)
		{
			this.owner = owner;
			this.physical = physical;
			this.mappedSize = mappedSize;
		}

		public void ReleaseCurrent()
		{
			if (mappedSize == 0)
				return;
			var address = physical;
			var size = mappedSize;
			owner.Release(address, size);
			physical = 0;
			mappedSize = 0;
		}
	}
}
