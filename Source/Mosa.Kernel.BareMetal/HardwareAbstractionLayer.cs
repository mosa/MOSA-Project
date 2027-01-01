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

	public override DeviceMemoryRegion MapDeviceMemory(ulong physicalAddress, ulong size, DeviceMemoryAttributes attributes)
	{
		if (PlatformArchitecture == PlatformArchitecture.RISCV64)
			return MapRISCV64DeviceMemory(physicalAddress, size, attributes);
		if (PlatformArchitecture != PlatformArchitecture.X86)
			throw new NotSupportedException("Device-memory mapping currently requires the x86 paging implementation");
		if (attributes != DeviceMemoryAttributes.Uncached)
			throw new NotSupportedException("Only uncached device-memory mappings are supported");
		if (!DeviceMemoryMapping.TryGetPageRange(physicalAddress, size, Page.Size, out var alignedAddress, out var alignedSize, out var mappingOffset))
			throw new ArgumentOutOfRangeException(nameof(size), "Invalid device-memory range");
		if (alignedAddress > uint.MaxValue || alignedSize > uint.MaxValue || alignedAddress + alignedSize > 0x100000000UL)
			throw new ArgumentOutOfRangeException(nameof(physicalAddress), "Device-memory range exceeds x86 physical addressing");
		if (!Platform.IsDeviceMappingRangeAllowed(alignedAddress, alignedSize))
			throw new InvalidOperationException("Device-memory range overlaps unavailable or kernel-owned physical memory");

		var pageCount = (uint)(alignedSize / Page.Size);
		var virtualAddress = VirtualPageAllocator.ReservePages(pageCount);
		try
		{
			for (var offset = 0u; offset < alignedSize; offset += Page.Size)
				Platform.PageTable.MapDevicePage(virtualAddress + offset, new Pointer(alignedAddress + offset));

			for (var offset = 0u; offset < alignedSize; offset += Page.Size)
				if (Platform.PageTable.GetPhysicalAddressFromVirtual(virtualAddress + offset) != new Pointer(alignedAddress + offset))
					throw new InvalidOperationException("Device-memory mapping verification failed");

			return new DeviceMemoryRegion(new ConstrainedPointer(virtualAddress, (uint)alignedSize), physicalAddress, size, attributes, mappingOffset);
		}
		catch
		{
			Debug.WriteLine("Unable to establish verified device-memory mapping: ", new Hex(physicalAddress));
			throw;
		}
	}

	private DeviceMemoryRegion MapRISCV64DeviceMemory(ulong physicalAddress, ulong size, DeviceMemoryAttributes attributes)
	{
		if (!BootOptions.IsValue("virtio", "mmio") || !BootOptions.IsValue("virtio-dma", "coherent"))
			throw new NotSupportedException("RISC-V device mapping requires the explicit coherent VirtIO-MMIO profile");
		if (attributes != DeviceMemoryAttributes.Uncached)
			throw new NotSupportedException("RISC-V identity device mappings require device-access semantics");
		if (!DeviceMemoryMapping.TryGetPageRange(physicalAddress, size, Page.Size, out var alignedAddress, out var alignedSize, out var mappingOffset) ||
			alignedSize > uint.MaxValue || !Platform.IsDeviceMappingRangeAllowed(alignedAddress, alignedSize))
			throw new ArgumentOutOfRangeException(nameof(physicalAddress), "Device-memory range is outside the discovered MMIO apertures");
		// This single-hart QEMU profile is permanently identity mapped. Volatile
		// register intrinsics provide device semantics; no uncached PTE claim is made.
		return new DeviceMemoryRegion(new Mosa.DeviceSystem.Misc.ConstrainedPointer(new Pointer(alignedAddress), (uint)alignedSize),
			physicalAddress, size, attributes, mappingOffset);
	}

	public override void EnableInterrupts() => Platform.Interrupt.Enable();

	public override void DisableInterrupts() => Platform.Interrupt.Disable();

	public override int ResolveHardwareInterrupt(uint interrupt, bool isa) => Platform.Interrupt.ResolveDeviceIRQ(interrupt, isa);

	public override bool ConfigureHardwareInterrupt(byte route, bool activeLow, bool levelTriggered, bool firstHandler)
		=> Platform.Interrupt.ConfigureDeviceIRQ(route, activeLow, levelTriggered, firstHandler);

	public override void EnableHardwareInterrupt(byte irq) => Platform.Interrupt.EnableIRQ(irq);

	public override void DisableHardwareInterrupt(byte irq) => Platform.Interrupt.DisableIRQ(irq);

	[NoSafePoint]
	public override uint SaveAndDisableInterrupts() => Platform.Interrupt.SaveAndDisable();

	[NoSafePoint]
	public override void RestoreInterrupts(uint state) => Platform.Interrupt.Restore(state);

	[NoSafePoint]
	public override void ServicePendingShootdown() => Platform.Interrupt.ServicePendingShootdown();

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
		if (PlatformArchitecture != PlatformArchitecture.X86 &&
			!(PlatformArchitecture == PlatformArchitecture.X64 && BootOptions.IsValue("virtio-dma", "identity")) &&
			!(PlatformArchitecture == PlatformArchitecture.RISCV64 && BootOptions.IsValue("virtio", "mmio") && BootOptions.IsValue("virtio-dma", "coherent")))
			throw new NotSupportedException("Owned DMA requires an explicitly configured identity/coherent platform");
		return DeviceMemoryOwner.Allocate(size, alignment);
	}

	public override void MemoryBarrier()
	{
		if ((PlatformArchitecture & PlatformArchitecture.X86AndX64) == 0 && PlatformArchitecture != PlatformArchitecture.RISCV64)
			throw new NotSupportedException("Memory barriers are not supported by this platform");
		if (PlatformArchitecture == PlatformArchitecture.RISCV64 && (!BootOptions.IsValue("virtio", "mmio") || !BootOptions.IsValue("virtio-dma", "coherent")))
			throw new NotSupportedException("RISC-V device barriers require the explicit coherent VirtIO-MMIO profile");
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
		if (PlatformArchitecture != PlatformArchitecture.X86 &&
			!(PlatformArchitecture == PlatformArchitecture.X64 && BootOptions.IsValue("virtio-dma", "identity")) &&
			!(PlatformArchitecture == PlatformArchitecture.RISCV64 && BootOptions.IsValue("virtio", "mmio") && BootOptions.IsValue("virtio-dma", "coherent")))
			throw new NotSupportedException("DMA synchronization requires a configured cache-coherent platform");
		// Supported x86 and single-hart QEMU RISC-V profiles are cache coherent.
		// Device fences order descriptor and payload accesses around publication.
		MemoryBarrier();
	}

	public override Action GetProcessorPause() => PauseProcessor;

	private static void PauseProcessor() => Platform.Pause();

	public override void DebugWrite(string message) => Debug.Write(message);

	public override void DebugWriteHex(ulong value) => Debug.WriteHex(value);

	public override void DebugWriteLine(string message) => Debug.WriteLine(message);

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key, string value) => Debug.WriteLineM1(severity, component, eventName, key, value);

	public override void DebugWriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) => Debug.WriteLineM1(severity, component, eventName, key1, value1, key2, value2);

	public override void DebugWriteLineM1Hex(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) => Debug.WriteLineM1Hex(severity, component, eventName, key1, value1, key2, value2);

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

	[NoSafePoint]
	public override void Out8(ushort address, byte data) => Platform.IO.Out8(address, data);

	public override void Out16(ushort address, ushort data) => Platform.IO.Out16(address, data);

	public override void Out32(ushort address, uint data) => Platform.IO.Out32(address, data);
}
