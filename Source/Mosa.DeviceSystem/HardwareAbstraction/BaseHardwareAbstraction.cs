// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Diagnostics.CodeAnalysis;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.HardwareAbstraction;

/// <summary>
/// The base class for the MOSA hardware abstraction layer. See the HardwareAbstractionLayer class of Mosa.Kernel.BareMetal for an
/// implementation.
/// </summary>
public abstract class BaseHardwareAbstraction
{
	public abstract uint PageSize { get; }

	public abstract PlatformArchitecture PlatformArchitecture { get; }

	public abstract ConstrainedPointer GetPhysicalMemory(Pointer address, uint size);

	public abstract void DisableInterrupts();

	public abstract void EnableInterrupts();

	public virtual int ResolveHardwareInterrupt(uint interrupt, bool isa) => interrupt < 32 ? (int)interrupt : -1;

	public virtual bool ConfigureHardwareInterrupt(byte route, bool activeLow, bool levelTriggered, bool firstHandler) => true;

	public virtual void EnableHardwareInterrupt(byte irq)
	{ }

	public virtual void DisableHardwareInterrupt(byte irq)
	{ }

	public abstract uint SaveAndDisableInterrupts();

	public abstract void RestoreInterrupts(uint state);

	[NoSafePoint]
	public virtual void ServicePendingShootdown()
	{ }

	public abstract void Sleep(uint milliseconds);

	public virtual bool TryDelayMicroseconds(uint microseconds) => false;

	public abstract void ProcessInterrupt(byte irq);

	public abstract ConstrainedPointer AllocateVirtualMemory(uint size, uint alignment);

	public abstract ConstrainedPointer AllocateDmaMemory(uint size, uint alignment);

	public virtual DeviceMemoryRegion MapDeviceMemory(ulong physicalAddress, ulong size, DeviceMemoryAttributes attributes)
		=> throw new NotSupportedException("Device-memory mapping is not supported by this platform");

	public virtual DmaBuffer AllocateDmaBuffer(uint size, uint alignment)
		=> throw new NotSupportedException("DMA allocation with a device address is not supported by this platform");

	public virtual void MemoryBarrier() => throw new NotSupportedException("Memory barriers are not supported by this platform");

	public virtual void SynchronizeDma(DmaBuffer buffer, DmaDirection direction)
		=> throw new NotSupportedException("DMA synchronization is not supported by this platform");

	public virtual bool TryGetTimestamp(out ulong timestamp, out ulong frequency)
	{
		timestamp = 0;
		frequency = 0;
		return false;
	}

	public virtual Action GetProcessorPause()
		=> throw new NotSupportedException("Processor pause is not supported by this platform");

	public abstract void DebugWrite(string message);

	public abstract void DebugWriteHex(ulong value);

	public abstract void DebugWriteLine(string message);

	public abstract void DebugWriteLineM1(string severity, string component, string eventName, string key, string value);

	public abstract void DebugWriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2);

	public abstract void DebugWriteLineM1Hex(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2);

	[DoesNotReturn]
	public abstract void Abort(string message);

	public abstract void Yield();

	public abstract byte In8(ushort address);

	public abstract ushort In16(ushort address);

	public abstract uint In32(ushort address);

	public abstract void Out8(ushort address, byte data);

	public abstract void Out16(ushort address, ushort data);

	public abstract void Out32(ushort address, uint data);
}
