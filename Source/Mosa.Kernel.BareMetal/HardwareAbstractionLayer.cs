// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Hardware Abstraction Layer
/// </summary>
public class HardwareAbstractionLayer : BaseHardwareAbstraction
{
	public override uint PageSize => Page.Size;

	public override PlatformArchitecture PlatformArchitecture => Platform.GetPlatformArchitecture();

	public override ConstrainedPointer GetPhysicalMemory(Pointer address, uint size)
		=> new(VirtualPageAllocator.MapPhysical(address, size, false), size);

	public override void EnableInterrupts() => Platform.Interrupt.Enable();

	public override void DisableInterrupts() => Platform.Interrupt.Disable();

	public override void EnableHardwareInterrupt(byte irq) => Platform.Interrupt.EnableIRQ(irq);

	public override void DisableHardwareInterrupt(byte irq) => Platform.Interrupt.DisableIRQ(irq);

	[NoSafePoint]
	public override uint SaveAndDisableInterrupts() => Platform.Interrupt.SaveAndDisable();

	[NoSafePoint]
	public override void RestoreInterrupts(uint state) => Platform.Interrupt.Restore(state);

	public override void ProcessInterrupt(byte irq) => HAL.ProcessInterrupt(irq);

	public override void Sleep(uint milliseconds)
	{
		// TODO
	}

	public override bool TryDelayMicroseconds(uint microseconds) => HardwareDelay.Wait(delayCounter, microseconds);

	private static readonly PerformanceCounter delayCounter = new();

	private sealed class PerformanceCounter : IHardwareDelayCounter
	{
		public uint Frequency => Platform.GetPerformanceCounterFrequency();
		public uint Mask => Platform.GetPerformanceCounterMask();
		public uint Read() => Platform.ReadPerformanceCounter();
	}

	public override ConstrainedPointer AllocateVirtualMemory(uint size, uint alignment) => VirtualMemoryAllocator.AllocateMemory(size, alignment);

	public override ConstrainedPointer AllocateDmaMemory(uint size, uint alignment)
	{
		if (size == 0 || (alignment > Page.Size && alignment % Page.Size != 0))
			throw new ArgumentOutOfRangeException(nameof(size));

		var pageCount64 = ((ulong)size + Page.Size - 1) / Page.Size;
		if (pageCount64 > uint.MaxValue / Page.Size)
			throw new ArgumentOutOfRangeException(nameof(size));

		var pageCount = (uint)pageCount64;
		var pageAlignment = alignment <= Page.Size ? 1 : alignment / Page.Size;
		var physicalAddress = PageFrameAllocator.Allocate(pageCount, pageAlignment);
		if (physicalAddress.IsNull)
			throw new InvalidOperationException("Unable to allocate contiguous DMA memory");

		var mappedAddress = VirtualPageAllocator.MapPhysical(physicalAddress, pageCount * Page.Size);
		if (mappedAddress.IsNull)
			throw new InvalidOperationException("Unable to map contiguous DMA memory");

		Internal.MemorySet(mappedAddress, 0, pageCount * Page.Size);
		return new ConstrainedPointer(mappedAddress, size);
	}

	public override DmaBuffer AllocateDmaBuffer(uint size, uint alignment)
	{
		if (PlatformArchitecture != PlatformArchitecture.X86)
			throw new NotSupportedException("Owned DMA allocation currently requires the x86 identity-mapped platform");
		return DeviceMemoryOwner.Allocate(size, alignment);
	}

	public override void MemoryBarrier()
	{
		if ((PlatformArchitecture & PlatformArchitecture.X86AndX64) == 0)
			throw new NotSupportedException("Memory barriers are not supported by this platform");
		Platform.Interrupt.MemoryBarrier();
	}

	public override void SynchronizeDma(DmaBuffer buffer, DmaDirection direction)
	{
		if (buffer == null)
			throw new ArgumentNullException(nameof(buffer));
		if (buffer.IsDisposed)
			throw new ObjectDisposedException(nameof(buffer));
		if (direction != DmaDirection.ToDevice && direction != DmaDirection.FromDevice && direction != DmaDirection.Bidirectional)
			throw new ArgumentOutOfRangeException(nameof(direction));
		if (PlatformArchitecture != PlatformArchitecture.X86)
			throw new NotSupportedException("DMA synchronization currently requires the cache-coherent x86 platform");
		// x86 DMA is cache coherent. A full compiler/CPU barrier orders descriptor
		// and payload accesses before publication and before consuming completion.
		MemoryBarrier();
	}

	public override Action GetProcessorPause() => PauseProcessor;

	private static void PauseProcessor() => Platform.Pause();

	public override void DebugWrite(string message) => Debug.Write(message);

	public override void DebugWriteLine(string message) => Debug.WriteLine(message);

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key, string value) => Debug.WriteLineM1(severity, component, eventName, key, value);

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) => Debug.WriteLineM1(severity, component, eventName, key1, value1, key2, value2);

	public override void Abort(string message)
	{
		Debug.WriteLineM1("E", "kernel", "hal.abort", "message", message ?? "Abort");
		Debug.Write("*** HAL Abort ***");
		Debug.WriteLine(message ?? "Abort");
		Debug.Fatal();
	}

	public override void Yield() => Platform.Scheduler.Yield();


	[NoSafePoint]
	public override byte In8(ushort address) => Platform.IO.In8(address);

	public override ushort In16(ushort address) => Platform.IO.In16(address);

	public override uint In32(ushort address) => Platform.IO.In32(address);

	public override void Out8(ushort address, byte data) => Platform.IO.Out8(address, data);

	public override void Out16(ushort address, ushort data) => Platform.IO.Out16(address, data);

	public override void Out32(ushort address, uint data) => Platform.IO.Out32(address, data);
}
