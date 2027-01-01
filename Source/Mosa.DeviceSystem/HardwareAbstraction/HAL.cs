// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.HardwareAbstraction;

/// <summary>
/// A static class used throughout the code base to call the hardware abstraction layer. It internally sets an instance of a
/// <see cref="BaseHardwareAbstraction"/> class, and effectively does nothing more than that, except from providing a
/// <see cref="HandleInterrupt"/> delegate method to handle interrupts coming from anywhere.
/// </summary>
public static class HAL
{
	public delegate void HandleInterrupt(byte irq);
	public delegate bool HandleInterruptTopHalf(byte irq);

	public static PlatformArchitecture PlatformArchitecture => hardwareAbstraction.PlatformArchitecture;

	private static BaseHardwareAbstraction hardwareAbstraction;
	private static HandleInterrupt handleInterrupt;
	private static HandleInterruptTopHalf topHalfInterruptHandler;

	public static void Set(BaseHardwareAbstraction abstraction) => hardwareAbstraction = abstraction;

	public static void SetInterruptHandler(HandleInterrupt method) => handleInterrupt = method;

	public static void SetInterruptTopHalfHandler(HandleInterruptTopHalf method) => topHalfInterruptHandler = method;

	public static void ProcessInterrupt(byte irq) => handleInterrupt?.Invoke(irq);

	[NoSafePoint]
	public static bool ProcessInterruptTopHalf(byte irq) => topHalfInterruptHandler != null && topHalfInterruptHandler.Invoke(irq);

	public static ConstrainedPointer GetPhysicalMemory(Pointer address, uint size) => hardwareAbstraction.GetPhysicalMemory(address, size);

	public static void DisableAllInterrupts() => hardwareAbstraction.DisableInterrupts();

	public static void EnableAllInterrupts() => hardwareAbstraction.EnableInterrupts();

	public static int ResolveHardwareInterrupt(uint interrupt, bool isa) => hardwareAbstraction.ResolveHardwareInterrupt(interrupt, isa);

	public static bool ConfigureHardwareInterrupt(byte route, bool activeLow, bool levelTriggered, bool firstHandler)
		=> hardwareAbstraction.ConfigureHardwareInterrupt(route, activeLow, levelTriggered, firstHandler);

	public static void EnableHardwareInterrupt(byte irq) => hardwareAbstraction.EnableHardwareInterrupt(irq);

	public static void DisableHardwareInterrupt(byte irq) => hardwareAbstraction.DisableHardwareInterrupt(irq);

	[NoSafePoint]
	public static uint SaveAndDisableInterrupts() => hardwareAbstraction.SaveAndDisableInterrupts();

	[NoSafePoint]
	public static void RestoreInterrupts(uint state) => hardwareAbstraction.RestoreInterrupts(state);

	[NoSafePoint]
	public static void ServicePendingShootdown() => hardwareAbstraction.ServicePendingShootdown();

	public static void Sleep(uint milliseconds) => hardwareAbstraction.Sleep(milliseconds);

	/// <summary>Waits at least the requested interval; returns false if the timer is unavailable, stalls, or the interval is too large.</summary>
	public static bool TryDelayMicroseconds(uint microseconds) => hardwareAbstraction.TryDelayMicroseconds(microseconds);

	public static ConstrainedPointer AllocateMemory(uint size, uint alignment) => hardwareAbstraction.AllocateVirtualMemory(size, alignment);

	public static ConstrainedPointer AllocateDmaMemory(uint size, uint alignment) => hardwareAbstraction.AllocateDmaMemory(size, alignment);

	public static DeviceMemoryRegion MapDeviceMemory(ulong physicalAddress, ulong size, DeviceMemoryAttributes attributes) => hardwareAbstraction.MapDeviceMemory(physicalAddress, size, attributes);

	public static DmaBuffer AllocateDmaBuffer(uint size, uint alignment) => hardwareAbstraction.AllocateDmaBuffer(size, alignment);

	public static void MemoryBarrier() => hardwareAbstraction.MemoryBarrier();

	public static void SynchronizeDma(DmaBuffer buffer, DmaDirection direction) => hardwareAbstraction.SynchronizeDma(buffer, direction);

	public static bool TryGetTimestamp(out ulong timestamp, out ulong frequency) => hardwareAbstraction.TryGetTimestamp(out timestamp, out frequency);

	public static void DebugWrite(string message) => hardwareAbstraction.DebugWrite(message);

	public static void DebugWriteHex(ulong value) => hardwareAbstraction.DebugWriteHex(value);

	public static void DebugWriteLine(string message) => hardwareAbstraction.DebugWriteLine(message);

	public static void DebugWriteLineM1(string severity, string component, string eventName, string key, string value) => hardwareAbstraction.DebugWriteLineM1(severity, component, eventName, key, value);

	public static void DebugWriteLineM1(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) => hardwareAbstraction.DebugWriteLineM1(severity, component, eventName, key1, value1, key2, value2);

	public static void DebugWriteLineM1Hex(string severity, string component, string eventName, string key1, string value1, string key2, ulong value2) => hardwareAbstraction.DebugWriteLineM1Hex(severity, component, eventName, key1, value1, key2, value2);

	[DoesNotReturn]
	public static void Abort(string message) => hardwareAbstraction.Abort(message);

	public static void Yield() => hardwareAbstraction.Yield();

	[NoSafePoint]
	public static byte In8(ushort address) => hardwareAbstraction.In8(address);

	public static ushort In16(ushort address) => hardwareAbstraction.In16(address);

	public static uint In32(ushort address) => hardwareAbstraction.In32(address);

	[NoSafePoint]
	public static void Out8(ushort address, byte data) => hardwareAbstraction.Out8(address, data);

	public static void Out16(ushort address, ushort data) => hardwareAbstraction.Out16(address, data);

	public static void Out32(ushort address, uint data) => hardwareAbstraction.Out32(address, data);
}
