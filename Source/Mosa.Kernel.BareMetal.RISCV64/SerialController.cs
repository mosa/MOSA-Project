// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>
/// Minimal polling driver for a firmware-discovered 16550-compatible UART.
/// </summary>
public static class SerialController
{
	private static ulong UartBase => PlatformInventory.UartAddress;
	private const uint LineStatus = 5;
	private const byte TransmitterEmpty = (byte)(1u << 5);
	private const byte ReceiverReady = 1;

	public static void Setup()
	{
		// OpenSBI and QEMU already configure the virt UART. Do not reprogram its
		// clock or divisor while the firmware console may still be active.
	}

	public static void Write(byte value)
	{
		var uart = new Pointer(UartBase);
		while ((ReadLineStatus() & TransmitterEmpty) == 0)
			Native.DeviceFence();

		Native.MmioStore8(uart, value);
		Native.DeviceFence();
	}

	public static byte Read()
	{
		while (!IsDataReady())
			Native.DeviceFence();

		return ReadDataRegister();
	}

	public static bool IsDataReady() => (ReadLineStatus() & ReceiverReady) != 0;

	public static byte ReadNonBlocking() => IsDataReady() ? ReadDataRegister() : (byte)0;

	public static byte ReadDataRegister()
	{
		Native.DeviceFence();
		return Native.MmioLoad8(new Pointer(UartBase));
	}

	public static byte ReadLineStatus()
	{
		Native.DeviceFence();
		return Native.MmioLoad8(new Pointer(UartBase + LineStatus));
	}

	public static void EnableReceiveInterrupt(bool enabled)
	{
		var uart = new Pointer(UartBase);
		const uint InterruptEnable = 1;
		const byte ReceiveDataAvailable = 1;
		Native.DeviceFence();
		var current = Native.MmioLoad8(uart + InterruptEnable);
		Native.MmioStore8(uart + InterruptEnable, enabled ? (byte)(current | ReceiveDataAvailable) : (byte)(current & ~ReceiveDataAvailable));
		Native.DeviceFence();
	}
}
