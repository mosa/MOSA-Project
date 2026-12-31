// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>
/// Single-hart QEMU virt interrupt routing. The platform inventory is fixed by
/// the validated virt device tree: 10 MHz timebase, PLIC at 0x0C000000, UART 10.
/// </summary>
[NoSafePoint]
public static class InterruptController
{
	private const ulong PlicAddress = 0x0C000000;
	private const uint PlicPriorityOffset = 0x000000;
	private const uint PlicEnableOffset = 0x002080; // hart 0 S-mode context 1
	private const uint PlicContextOffset = 0x201000;
	private const uint PlicPriorityThresholdOffset = 0x000000;
	private const uint PlicClaimOffset = 0x000004;
	private const uint MaximumInterrupt = 95;
	private const uint UartInterrupt = 10;
	private const ulong TimerFrequency = 10000000;
	private const ulong TimerInterval = TimerFrequency / 100;

	private static InterruptHandler handler;
	private static ulong timerTicks;
	private static uint externalInterrupts;
	private static bool initialized;
	// Preallocated before interrupts are enabled; dispatch only performs scalar
	// reads/writes and never allocates or invokes the deferred worker.
	private static readonly uint[] desiredEnableWords = new uint[(MaximumInterrupt + 32) / 32];

	[NoSafePoint]
	public static ulong GetTimerTickCount() => timerTicks;

	[NoSafePoint]
	public static uint GetExternalInterruptCount() => externalInterrupts;

	public static void Initialize()
	{
		Native.DisableInterrupts();
		Native.SetInterruptSources(0);
		Native.SetSoftwareInterrupt(false);
		Native.SetTimerInterrupt(false);
		Native.SetExternalInterrupt(false);
		handler = null;
		timerTicks = 0;
		externalInterrupts = 0;

		var plic = new Pointer(PlicAddress);
		for (var interrupt = 1u; interrupt <= MaximumInterrupt; interrupt++)
		{
			plic.Store32(PlicPriorityOffset + interrupt * 4, 0);
			SetPlicEnabled(interrupt, false);
		}
		plic.Store32(PlicContextOffset + PlicPriorityThresholdOffset, 0);
		Native.InstallTrapEntry();
		initialized = true;
	}

	public static void SetHandler(InterruptHandler interruptHandler) => handler = interruptHandler;

	internal static void ConfigureSchedulerTimer() => ArmTimer();

	public static void InitializeRouting()
	{
		if (!initialized)
			Debug.Fatal();

		Native.SetTimerInterrupt(true);
		Native.SetExternalInterrupt(true);
		ArmTimer();
	}

	public static void EnableUartInterruptForProbe(bool enabled)
	{
		var plic = new Pointer(PlicAddress);
		plic.Store32(PlicPriorityOffset + UartInterrupt * 4, enabled ? 1u : 0u);
		SerialController.EnableReceiveInterrupt(enabled);
		SetDesiredPlicEnabled(UartInterrupt, enabled);
	}

	internal static void Enable() => Native.EnableInterrupts();
	internal static void Disable() => Native.DisableInterrupts();
	internal static uint SaveAndDisableInterrupts() => Native.SaveAndDisableInterrupts();
	internal static void RestoreInterrupts(uint state) => Native.RestoreInterrupts(state);

	internal static void EnableIRQ(byte irq) => SetDesiredPlicEnabled(irq, true);
	internal static void DisableIRQ(byte irq) => SetDesiredPlicEnabled(irq, false);

	internal static int GetDeviceIRQ(uint interrupt) => interrupt > 0 && interrupt <= MaximumInterrupt ? (int)interrupt : -1;

	internal static int ResolveDeviceIRQ(uint interrupt, bool isa) => !isa && interrupt > 0 && interrupt <= MaximumInterrupt ? (int)interrupt : -1;

	internal static bool ConfigureDeviceIRQ(byte route, bool activeLow, bool levelTriggered, bool firstHandler)
	{
		// QEMU virt's PLIC uses high-level triggers; active-low and edge-triggered
		// routes cannot be represented by this initial controller.
		if (activeLow || !levelTriggered || route == 0 || route > MaximumInterrupt)
			return false;
		var plic = new Pointer(PlicAddress);
		plic.Store32(PlicPriorityOffset + (uint)route * 4, 1);
		return true;
	}

	internal static void Dispatch(Pointer frame)
	{
		var cause = frame.Load64(TrapFrame.CauseOffset);
		var interrupt = (cause & (1UL << 63)) != 0;
		var code = (uint)(cause & 0xFF);
		if (!interrupt)
		{
			if (code == 3)
			{
				DispatchSchedulerRequest(frame);
				return;
			}

			WriteFatalTrap(frame);
			Debug.Fatal();
			return;
		}

		switch (code)
		{
			case 5:
				timerTicks++;
				ArmTimer();
				BareMetal.Scheduler.ClockInterrupt(frame);
				return;

			case 9:
				DispatchExternal();
				return;

			default:
				WriteFatalTrap(frame);
				Debug.Fatal();
				return;
		}
	}

	private static void DispatchSchedulerRequest(Pointer frame)
	{
		var pc = frame.Load64(TrapFrame.ExceptionPCOffset);
		frame.Store64(TrapFrame.ExceptionPCOffset, pc + 4);
		switch (frame.Load64(TrapFrame.RegisterOffset(10)))
		{
			case 0:
				BareMetal.Scheduler.ClockInterrupt(frame);
				return;

			case 1:
				BareMetal.Scheduler.YieldCurrentThread(frame);
				return;

			case 2:
				BareMetal.Scheduler.TerminateCurrentThread(frame);
				return;

			case 3:
				BareMetal.Scheduler.SystemCall(frame, new Pointer(frame.Load64(TrapFrame.StackPointerOffset)));
				return;

			default:
				WriteFatalTrap(frame);
				Debug.Fatal();
				return;
		}
	}

	private static void DispatchExternal()
	{
		var plic = new Pointer(PlicAddress);
		var context = plic + PlicContextOffset;
		var claim = context.Load32(PlicClaimOffset);
		if (claim == 0)
			return;
		if (claim > MaximumInterrupt)
		{
			context.Store32(PlicClaimOffset, claim);
			Debug.Fatal();
			return;
		}

		externalInterrupts++;
		var wasEnabled = IsPlicEnabled(claim);
		SetPlicEnabled(claim, false);
		handler?.Invoke(claim, 0);
		context.Store32(PlicClaimOffset, claim);
		SetPlicEnabled(claim, wasEnabled && IsDesiredEnabled(claim));
	}

	private static bool IsDesiredEnabled(uint interrupt)
	{
		var word = interrupt / 32;
		return (desiredEnableWords[word] & (1u << (int)(interrupt % 32))) != 0;
	}

	private static bool IsPlicEnabled(uint interrupt)
	{
		var plic = new Pointer(PlicAddress);
		var offset = PlicEnableOffset + interrupt / 32 * 4;
		return (plic.Load32(offset) & (1u << (int)(interrupt % 32))) != 0;
	}

	private static void ArmTimer()
	{
		var now = Native.ReadCsrrw(0xC01); // time CSR; OpenSBI provides it to S-mode
		// Do not chase missed deadlines in the trap path. This bounds interrupt
		// latency work and avoids an immediate retrigger storm after a delayed trap.
		var deadline = now + TimerInterval;
		Native.SetTimer((long)deadline);
	}

	private static void SetDesiredPlicEnabled(uint interrupt, bool enabled)
	{
		var mask = 1u << (int)(interrupt % 32);
		var word = interrupt / 32;
		var state = Native.SaveAndDisableInterrupts();
		desiredEnableWords[word] = enabled ? desiredEnableWords[word] | mask : desiredEnableWords[word] & ~mask;
		SetPlicEnabled(interrupt, enabled);
		Native.RestoreInterrupts(state);
	}

	private static void SetPlicEnabled(uint interrupt, bool enabled)
	{
		if (interrupt == 0 || interrupt > MaximumInterrupt)
			throw new System.ArgumentOutOfRangeException(nameof(interrupt));
		var plic = new Pointer(PlicAddress);
		var offset = PlicEnableOffset + interrupt / 32 * 4;
		var mask = 1u << (int)(interrupt % 32);
		var state = Native.SaveAndDisableInterrupts();
		var current = plic.Load32(offset);
		plic.Store32(offset, enabled ? current | mask : current & ~mask);
		Native.Fence();
		Native.RestoreInterrupts(state);
	}

	private static void WriteFatalTrap(Pointer frame)
	{
		Debug.WriteLineM1HexPair("E", "interrupt", "riscv64.trap", "cause", frame.Load64(TrapFrame.CauseOffset), "value", frame.Load64(TrapFrame.ValueOffset));
		Debug.WriteLineM1HexPair("E", "interrupt", "riscv64.trap.address", "pc", frame.Load64(TrapFrame.ExceptionPCOffset), "status", frame.Load64(TrapFrame.StatusOffset));
	}
}
