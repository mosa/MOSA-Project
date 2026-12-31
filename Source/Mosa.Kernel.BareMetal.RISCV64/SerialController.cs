// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>
/// Minimal polling driver for the QEMU virt 16550 UART.
/// </summary>
public static class SerialController
{
	private const ulong UartBase = 0x10000000;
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
		while ((uart.Load8(LineStatus) & TransmitterEmpty) == 0)
		{
		}

		uart.Store8(0, value);
	}

	public static byte Read()
	{
		var uart = new Pointer(UartBase);
		while (!IsDataReady())
		{
		}

		return uart.Load8(0);
	}

	public static bool IsDataReady() => (new Pointer(UartBase).Load8(LineStatus) & ReceiverReady) != 0;

	public static byte ReadNonBlocking()
	{
		var uart = new Pointer(UartBase);
		return (uart.Load8(LineStatus) & ReceiverReady) != 0 ? uart.Load8(0) : (byte)0;
	}

	public static byte ReadDataRegister() => new Pointer(UartBase).Load8(0);

	public static byte ReadLineStatus() => new Pointer(UartBase).Load8(LineStatus);

	public static void EnableReceiveInterrupt(bool enabled)
	{
		var uart = new Pointer(UartBase);
		const uint InterruptEnable = 1;
		const byte ReceiveDataAvailable = 1;
		var current = uart.Load8(InterruptEnable);
		uart.Store8(InterruptEnable, enabled ? (byte)(current | ReceiveDataAvailable) : (byte)(current & ~ReceiveDataAvailable));
	}
}
