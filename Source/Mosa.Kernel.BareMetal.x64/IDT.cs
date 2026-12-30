// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[Mosa.Runtime.NoSafePoint]
public static partial class IDT
{
	private const uint EntryCount = 256;
	private const uint EntrySize = 16;
	private const uint InterruptFrameVectorOffset = 15 * 8;
	private const uint InterruptFrameErrorOffset = InterruptFrameVectorOffset + 8;
	private const uint InterruptFrameInstructionOffset = InterruptFrameErrorOffset + 8;
	private const uint InterruptFrameRaxOffset = 14 * 8;
	private const byte UnitTestVector = InterruptVector.UnitTestSignal;
	private const byte SpuriousVector = 255;
	private const byte InterruptGate = 0x8E;

	private static Pointer IDTTable;
	private static Pointer IDTR;
	private static Pointer DivideByZeroTrampoline;
	private static Pointer DivideOverflowTrampoline;
	private static ushort CodeSelector;
	private static InterruptHandler Interrupt;
	private static bool schedulerTest;

	public static void Setup()
	{
		Setup(BootPageAllocator.AllocatePage(), BootPageAllocator.AllocatePage());
	}

	public static void Setup(Pointer table, Pointer descriptor)
	{
		Debug.WriteLineM1("D", "interrupt", "x64_idt.setup.begin");

		if (table.IsNull || descriptor.IsNull)
			Debug.Fatal();

		Interrupt = null;
		DivideByZeroTrampoline = GetAddress(new Action(ThrowDivideByZero));
		DivideOverflowTrampoline = GetAddress(new Action(ThrowDivideOverflow));
		schedulerTest = Scheduler.IsEnabled;
		IDTTable = table;
		IDTR = descriptor;
		CodeSelector = (ushort)Native.GetCS();
		Page.ClearPage(IDTTable);
		Page.ClearPage(IDTR);

		SetExceptionHandlers();
		Set(32, GetAddress(new Action(IRQ32)));
		Set(33, GetAddress(new Action(IRQ33)));
		Set(34, GetAddress(new Action(IRQ34)));
		Set(35, GetAddress(new Action(IRQ35)));
		Set(36, GetAddress(new Action(IRQ36)));
		Set(37, GetAddress(new Action(IRQ37)));
		Set(38, GetAddress(new Action(IRQ38)));
		Set(39, GetAddress(new Action(IRQ39)));
		Set(40, GetAddress(new Action(IRQ40)));
		Set(41, GetAddress(new Action(IRQ41)));
		Set(42, GetAddress(new Action(IRQ42)));
		Set(43, GetAddress(new Action(IRQ43)));
		Set(44, GetAddress(new Action(IRQ44)));
		Set(45, GetAddress(new Action(IRQ45)));
		Set(46, GetAddress(new Action(IRQ46)));
		Set(47, GetAddress(new Action(IRQ47)));
		Set(48, GetAddress(new Action(IRQ48)));
		SetExtendedHandlers();

		IDTR.Store16(0, (ushort)(EntryCount * EntrySize - 1));
		IDTR.Store64(2, IDTTable.ToUInt64());
		Native.Lidt(IDTR.ToUInt64());

		Debug.WriteLineM1("I", "interrupt", "x64_idt.setup.complete");
	}

	internal static bool PrepareProcessor(Pointer table, Pointer descriptor)
	{
		if (IDTTable.IsNull || table.IsNull || descriptor.IsNull ||
			!PageTable.IsWritableRange(table, Page.Size) || !PageTable.IsWritableRange(descriptor, 10))
			return false;
		for (var offset = 0u; offset < EntryCount * EntrySize; offset++)
			table.Store8(offset, IDTTable.Load8(offset));
		descriptor.Store16(0, (ushort)(EntryCount * EntrySize - 1));
		descriptor.Store64(2, table.ToUInt64());
		return true;
	}

	internal static bool SetupProcessor()
	{
		if (IDTR.IsNull || CodeSelector != (ushort)Native.GetCS())
			return false;
		Native.Lidt(IDTR.ToUInt64());
		return true;
	}

	internal static bool SetupProcessor(Pointer descriptor)
	{
		if (descriptor.IsNull || CodeSelector != (ushort)Native.GetCS())
			return false;
		Native.Lidt(descriptor.ToUInt64());
		return true;
	}

	public static void SetInterruptHandler(InterruptHandler handler)
	{
		Interrupt = handler;
	}

	private static uint TestInterruptVector;
	private static uint TestInterruptError;
	private static int TestInterruptCount;

	public static bool TestInterrupt()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		var disabledState = Platform.Interrupt.SaveAndDisable();
		var previousHandler = Interrupt;
		var initialQueueLength = InterruptQueue.GetLength();
		TestInterruptCount = 0;
		Interrupt = TestInterruptHandler;
		Native.Int(32);
		var firstReceived = TestInterruptCount == 1 && TestInterruptVector == 32 && TestInterruptError == 0 && InterruptQueue.GetLength() == initialQueueLength;
		Native.Int(47);
		var secondReceived = TestInterruptCount == 2 && TestInterruptVector == 47 && TestInterruptError == 0 && InterruptQueue.GetLength() == initialQueueLength + 1;
		Native.Int(UnitTestVector);
		var thirdReceived = TestInterruptCount == 3 && TestInterruptVector == UnitTestVector && TestInterruptError == 0 && InterruptQueue.GetLength() == initialQueueLength + 2;
		const int spuriousRounds = 4096;
		for (var round = 0; round < spuriousRounds; round++)
			Native.Int(SpuriousVector);

		var spuriousHandlerCount = TestInterruptCount;
		var spuriousQueueLength = InterruptQueue.GetLength();
		var spuriousIgnored = spuriousHandlerCount == 3 && spuriousQueueLength == initialQueueLength + 2;
		var queueContents = InterruptQueue.TryRemoveCoalescedTailPair(47, UnitTestVector, initialQueueLength);
		Interrupt = previousHandler;
		Platform.Interrupt.Restore(disabledState);
		var restoredDisabledState = Platform.Interrupt.SaveAndDisable();
		Platform.Interrupt.Restore(state);
		var restoredState = Platform.Interrupt.SaveAndDisable();
		Platform.Interrupt.Restore(restoredState);

		Debug.WriteLine("spurious.software rounds=" + spuriousRounds + " handler_before=3 handler_after=" + spuriousHandlerCount + " queue_before=" + (initialQueueLength + 2) + " queue_after=" + spuriousQueueLength);
		return queueContents && firstReceived && secondReceived && thirdReceived && spuriousIgnored && (state & 0x200) != 0 &&
			(disabledState & 0x200) == 0 && (restoredDisabledState & 0x200) == 0 &&
			(restoredState & 0x200) != 0;
	}

	public static bool TestHardwareInterrupt()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		var previousHandler = Interrupt;
		var masterMask = Native.In8(0x21);
		var slaveMask = Native.In8(0xA1);
		Native.Out8(0x21, 0xFE);
		Native.Out8(0xA1, 0xFF);
		TestInterruptCount = 0;
		Interrupt = TestInterruptHandler;
		Native.Sti();

		for (var iteration = 0; iteration < 10000000 && Interlocked.CompareExchange(ref TestInterruptCount, 0, 0) < 2; iteration++)
			Native.Pause();

		Native.Cli();
		var received = TestInterruptCount >= 2 && TestInterruptVector == 32 && TestInterruptError == 0;
		Native.Out8(0x21, masterMask);
		Native.Out8(0xA1, slaveMask);
		Interrupt = previousHandler;
		Platform.Interrupt.Restore(state);
		return received;
	}

	private static void TestInterruptHandler(uint vector, uint errorCode)
	{
		TestInterruptVector = vector;
		TestInterruptError = errorCode;
		Interlocked.Increment(ref TestInterruptCount);
	}

	private static Pointer GetAddress(Action handler) => Intrinsic.GetDelegateMethodAddress(handler);

	private static void Set(uint vector, Pointer address)
	{
		var entry = IDTTable + vector * EntrySize;
		var offset = address.ToUInt64();

		entry.Store16(0, (ushort)offset);
		entry.Store16(2, CodeSelector);
		entry.Store8(4, 0);
		entry.Store8(5, InterruptGate);
		entry.Store16(6, (ushort)(offset >> 16));
		entry.Store32(8, (uint)(offset >> 32));
		entry.Store32(12, 0);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ProcessInterrupt(Pointer stackStatePointer)
	{
		var vector = stackStatePointer.Load64(InterruptFrameVectorOffset);
		var errorCode = stackStatePointer.Load64(InterruptFrameErrorOffset);

		if (vector == 0)
		{
			HandleDivideError(stackStatePointer);
			return;
		}

		if (vector == SpuriousVector)
		{
			DeferredIrqDiagnostics.RecordSpurious();
			return;
		}

		if (vector == WakeupIpi.Vector)
		{
			if (ApIpiProbe.IsArmed)
				ApIpiProbe.HandleInterrupt();
			else
				WakeupIpi.HandleInterrupt();
			return;
		}

		if (vector == InterruptVector.SchedulerTimer)
		{
			if (ApStartup.IsEnabled)
			{
				ApStartup.SendEndOfInterrupt();
				BareMetal.Scheduler.ClockInterrupt(stackStatePointer);
			}
			else if (ApIpiProbe.IsTimerArmed)
				ApIpiProbe.HandleInterrupt();
			return;
		}

		if (vector == InterruptVector.Reschedule)
		{
			ApStartup.SendEndOfInterrupt();
			BareMetal.Scheduler.RescheduleInterrupt(stackStatePointer);
			return;
		}

		if (vector == TlbShootdown.Vector)
		{
			TlbShootdown.HandleInterrupt();
			return;
		}

		if (vector == UnitTestVector)
		{
			Interrupt?.Invoke((uint)vector, (uint)errorCode);
			InterruptManager.ProcessInterrupt((uint)vector, (uint)errorCode);
			return;
		}

		if (schedulerTest)
		{
			if (vector == Scheduler.StartVector)
			{
				BareMetal.Scheduler.ClockInterrupt(stackStatePointer);
				return;
			}
			if (vector == Scheduler.YieldVector)
			{
				BareMetal.Scheduler.YieldCurrentThread(stackStatePointer);
				return;
			}
			if (vector == Scheduler.TerminationVector)
			{
				BareMetal.Scheduler.TerminateCurrentThread(stackStatePointer);
				return;
			}
			if (vector == Scheduler.SystemCallVector)
			{
				BareMetal.Scheduler.SystemCall(stackStatePointer, new Pointer(stackStatePointer.Load64(112)));
				return;
			}
		}

		if (IoApicInterrupts.GetRouteForVector((uint)vector) >= 0)
		{
			DeferredIrqDiagnostics.RecordIoApicDelivery((uint)vector);
			Interrupt?.Invoke((uint)vector, (uint)errorCode);
			if (vector != 32)
				InterruptManager.ProcessInterrupt((uint)vector, (uint)errorCode);

			LocalAPIC.SendEndOfInterrupt(IoApicBootstrap.LocalApicMapping);
			DeferredIrqDiagnostics.RecordIoApicEoi((uint)vector);
			DeferredIrqDiagnostics.RecordIoApicFinish((uint)vector);
			if (schedulerTest && vector == 32)
				BareMetal.Scheduler.ClockInterrupt(stackStatePointer);
			return;
		}

		if (vector < 32 || vector >= 48)
		{
			Debug.WriteLineHex("x64.IDT: unexpected interrupt vector ", vector, " error ", errorCode);
			Debug.WriteLineM1("E", "interrupt", "x64_idt.unexpected_vector", "vector", vector, "error", errorCode);
			Debug.Fatal();
		}

		DeferredIrqDiagnostics.RecordPicDelivery((uint)vector);
		Interrupt?.Invoke((uint)vector, (uint)errorCode);
		if (vector != 32)
			InterruptManager.ProcessInterrupt((uint)vector, (uint)errorCode);
		PIC.SendEndOfInterrupt((uint)vector);
		DeferredIrqDiagnostics.RecordPicFinish((uint)vector);
		if (schedulerTest && vector == 32)
			BareMetal.Scheduler.ClockInterrupt(stackStatePointer);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ThrowDivideByZero()
	{
		Intrinsic.SuppressStackFrame();
		Native.DivideByZeroFault();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void ThrowDivideOverflow()
	{
		Intrinsic.SuppressStackFrame();
		Native.DivideOverflowFault();
	}

	private static void HandleDivideError(Pointer frame)
	{
		var address = frame.Load64(InterruptFrameInstructionOffset);
		var instruction = new Pointer(address);
		var first = instruction.Load8();
		var hasRex = (first & 0xF0) == 0x40;
		var rex = hasRex ? first : 0;
		var offset = hasRex ? 1 : 0;
		var opcode = instruction.Load8(offset);
		var modrm = instruction.Load8(offset + 1);
		var register = (modrm & 7) | ((rex & 1) << 3);
		if (opcode != 0xF7 || (modrm & 0xF0) != 0xF0 || register == 4)
		{
			Debug.WriteLineM1Hex("E", "interrupt", "x64_idt.divide_fault_unsupported", "address", address);
			Debug.Fatal();
			return;
		}

		var registerOffset = register switch
		{
			0 => 112u,
			1 => 104u,
			2 => 96u,
			3 => 88u,
			5 => 80u,
			6 => 72u,
			7 => 64u,
			_ => (uint)(15 - register) * 8
		};
		var divisor = frame.Load64(registerOffset);
		if ((rex & 8) == 0)
			divisor = (uint)divisor;

		// The trampoline pushes RAX as a return address; the unwinder subtracts one to find the faulting instruction.
		frame.Store64(InterruptFrameRaxOffset, address + 1);
		frame.Store64(InterruptFrameInstructionOffset, divisor == 0 ? DivideByZeroTrampoline.ToUInt64() : DivideOverflowTrampoline.ToUInt64());
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ32()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ32();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ33()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ33();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ34()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ34();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ35()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ35();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ36()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ36();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ37()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ37();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ38()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ38();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ39()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ39();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ40()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ40();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ41()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ41();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ42()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ42();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ43()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ43();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ44()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ44();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ45()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ45();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ46()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ46();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IRQ47()
	{
		Intrinsic.SuppressStackFrame();
		Native.IRQ47();
	}
}
