// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM32;

/// <summary>
/// SerialController
/// </summary>
public static class SerialController
{
	private const int DataRegister = 0x00;
	private const int FlagRegister = 0x18;
	private const int IntegerBaudRateRegister = 0x24;
	private const int FractionalBaudRateRegister = 0x28;
	private const int LineControlRegister = 0x2C;
	private const int ControlRegister = 0x30;
	private const int InterruptClearRegister = 0x44;
	private const uint TransmitFifoFull = 1u << 5;
	private const uint ReceiveFifoEmpty = 1u << 4;

	internal static Pointer UARTBase;

	public static Pointer UART { [NoSafePoint] get => UARTBase; }

	public static void Setup()
	{
		UARTBase = new Pointer(SystemBoard.BoardType == BoardType.RaspberryPi2 ? 0x3F201000 : 0x20201000);
		UARTBase.Store32(ControlRegister, 0);
		UARTBase.Store32(InterruptClearRegister, 0x7FF);
		UARTBase.Store32(IntegerBaudRateRegister, 1);
		UARTBase.Store32(FractionalBaudRateRegister, 40);
		UARTBase.Store32(LineControlRegister, 0x70);
		UARTBase.Store32(ControlRegister, 0x301);
	}

	public static void Write(byte data)
	{
		var uartBase = UARTBase;
		while ((uartBase.Load32(FlagRegister) & TransmitFifoFull) != 0)
		{ }

		uartBase.Store32(DataRegister, data);
	}

	public static byte Read()
	{
		var uartBase = UARTBase;
		while ((uartBase.Load32(FlagRegister) & ReceiveFifoEmpty) != 0)
		{ }

		return (byte)uartBase.Load32(DataRegister);
	}

	public static bool IsDataReady()
	{
		var uartBase = UARTBase;
		return (uartBase.Load32(FlagRegister) & ReceiveFifoEmpty) == 0;
	}
}
