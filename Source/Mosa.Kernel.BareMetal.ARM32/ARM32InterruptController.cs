// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.ARM32;

namespace Mosa.Kernel.BareMetal.ARM32;

internal static class ARM32InterruptController
{
	private const uint VectorBaseAddress = 0x02FF0000;
	private const uint VectorAreaSize = 0x1000;
	private const uint IRQStackTop = VectorBaseAddress + 0x10000;
	private const uint IRQDisableBit = 1u << 7;
	private const uint IRQMode = 0x12;
	private const uint GPUInterruptPendingBit = 1u << 8;
	private const uint InterruptControllerOffset = 0xB200;
	private const uint LocalInterruptControllerAddress = 0x40000000;
	private const uint IRQPending1Offset = 0x04;
	private const uint IRQEnable1Offset = 0x10;
	private const uint IRQDisable1Offset = 0x1C;
	private const uint IRQDisable2Offset = 0x20;
	private const uint IRQDisableBasicOffset = 0x2C;
	private const uint FIQControlOffset = 0x0C;
	private const uint LocalIRQsPending0Offset = 0x60;
	private const uint IRQVectorOffset = 0x18;
	private const uint TrampolineOffset = 0x100;
	private const uint FunctionAddressOffset = TrampolineOffset + 0x24;
	private const uint DataCacheLineSize = 32;
	private const uint IRQMask = 0xFFFFFFFF;

	private static Pointer interruptController;
	private static Pointer vectorBase;
	private static uint enabledIRQs;
	private static InterruptHandler handler;
	private static readonly Action IRQDispatchDelegate = DispatchInterrupt;

	internal static void Setup()
	{
		if (SystemBoard.BoardType is not (BoardType.RaspberryPi2 or BoardType.RaspberryPi3))
			throw new NotSupportedException($"ARM32 IRQ setup is not supported for board {SystemBoard.BoardType}.");

		interruptController = MMIO.MMIOBas + InterruptControllerOffset;
		vectorBase = new Pointer(VectorBaseAddress);
		enabledIRQs = 0;
		handler = null;

		var cpsr = Native.ReadCPSR();
		Native.WriteCPSR((cpsr & ~0x1Fu) | IRQMode | IRQDisableBit);
		Native.SetIRQStack(new Pointer(IRQStackTop));
		Native.WriteCPSR(cpsr | IRQDisableBit);

		interruptController.Store32(IRQDisable1Offset, IRQMask);
		interruptController.Store32(IRQDisable2Offset, IRQMask);
		interruptController.Store32(IRQDisableBasicOffset, IRQMask);
		interruptController.Store32(FIQControlOffset, 0);
		InstallIRQVector();
	}

	internal static void SetHandler(InterruptHandler interruptHandler) => handler = interruptHandler;

	internal static void EnableIRQ(byte irq)
	{
		if (irq >= 32)
			throw new ArgumentOutOfRangeException(nameof(irq));

		var mask = 1u << irq;
		enabledIRQs |= mask;
		interruptController.Store32(IRQEnable1Offset, mask);
	}

	internal static void DisableIRQ(byte irq)
	{
		if (irq >= 32)
			throw new ArgumentOutOfRangeException(nameof(irq));

		var mask = 1u << irq;
		interruptController.Store32(IRQDisable1Offset, mask);
		enabledIRQs &= ~mask;
	}

	[NoSafePoint]
	internal static void EnableInterrupts() => Native.WriteCPSR(Native.ReadCPSR() & ~IRQDisableBit);

	[NoSafePoint]
	internal static void DisableInterrupts() => Native.WriteCPSR(Native.ReadCPSR() | IRQDisableBit);

	[NoSafePoint]
	internal static uint SaveAndDisableInterrupts()
	{
		var state = Native.ReadCPSR();
		Native.WriteCPSR(state | IRQDisableBit);
		return state;
	}

	[NoSafePoint]
	internal static void RestoreInterrupts(uint state) => Native.WriteCPSR(state);

	private static void InstallIRQVector()
	{
		for (var offset = 0u; offset < VectorAreaSize; offset += sizeof(uint))
			vectorBase.Store32(offset, 0xEAFFFFFE);

		vectorBase.Store32(IRQVectorOffset, 0xEA000038);
		vectorBase.Store32(TrampolineOffset, 0xE92D5FFF);
		vectorBase.Store32(TrampolineOffset + 4, 0xE10F0000);
		vectorBase.Store32(TrampolineOffset + 8, 0xE92D0003);
		vectorBase.Store32(TrampolineOffset + 12, 0xE59F000C);
		vectorBase.Store32(TrampolineOffset + 16, 0xE12FFF30);
		vectorBase.Store32(TrampolineOffset + 20, 0xE8BD0003);
		vectorBase.Store32(TrampolineOffset + 24, 0xE16FF000);
		vectorBase.Store32(TrampolineOffset + 28, 0xE8BD5FFF);
		vectorBase.Store32(TrampolineOffset + 32, 0xE25EF004);
		vectorBase.Store32(FunctionAddressOffset, Intrinsic.GetDelegateMethodAddress(IRQDispatchDelegate).ToUInt32());

		for (var offset = 0u; offset <= FunctionAddressOffset; offset += DataCacheLineSize)
			Native.CleanDataCacheLine(vectorBase + offset);

		Native.DataSyncBarrier();
		Native.InvalidateInstructionCache();
		Native.DataSyncBarrier();
		Native.InstructionSyncBarrier();
		Native.WriteVectorBase(vectorBase);
		Native.InstructionSyncBarrier();
	}

	[NoSafePoint]
	private static void DispatchInterrupt()
	{
		var localInterrupts = new Pointer(LocalInterruptControllerAddress);
		if ((localInterrupts.Load32(LocalIRQsPending0Offset) & GPUInterruptPendingBit) == 0)
			return;

		var pending = interruptController.Load32(IRQPending1Offset) & enabledIRQs;
		for (byte irq = 0; irq < 32; irq++)
			if ((pending & (1u << irq)) != 0)
				handler?.Invoke(irq, 0);
	}
}
