// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.ARM64;

namespace Mosa.Kernel.BareMetal.ARM64;

[NoSafePoint]
internal static class InterruptController
{
	private const ulong GicDistributorAddress = 0x08000000;
	private const ulong GicRedistributorAddress = 0x080A0000;
	private const uint GicRedistributorStride = 0x20000;
	private const uint GicRedistributorSgiOffset = 0x10000;
	private const uint PhysicalTimerInterrupt = 30;
	private const uint SpuriousInterruptLimit = 1020;
	private const uint PollLimit = 20000000;

	private static Pointer distributor;
	private static uint timerTicks;
	private static InterruptHandler handler;

	internal static void Initialize()
	{
		Native.DisableInterrupts();
		distributor = new Pointer(GicDistributorAddress);
		timerTicks = 0;
		handler = null;

		var control = distributor.Load32();
		distributor.Store32(0, control & ~3u);
		Native.Dsb();

		var interruptCount = ((distributor.Load32(4) & 0x1F) + 1) * 32;
		if (interruptCount > 1020)
			interruptCount = 1020;

		for (var index = 0u; index < interruptCount / 32; index++)
			distributor.Store32(0x80 + index * 4, uint.MaxValue);

		var bootstrapAffinity = Native.MrsMpidrEl1() & 0x000000FF00FFFFFFUL;
		for (var interrupt = 32u; interrupt < interruptCount; interrupt++)
			distributor.Store64(0x6000 + interrupt * 8, bootstrapAffinity);

		Native.Dsb();
		distributor.Store32(0, (control & ~3u) | 0x10u);
		Native.Dsb();
		distributor.Store32(0, (control & ~1u) | 0x12u);
		Native.Dsb();
		InitializeCurrentProcessor();
	}

	internal static void SetHandler(InterruptHandler interruptHandler) => handler = interruptHandler;

	internal static void InitializeCurrentProcessor()
	{
		var redistributor = FindCurrentRedistributor();
		var waker = redistributor.Load32(0x14);
		redistributor.Store32(0x14, waker & ~2u);

		var attempt = 0u;
		while ((redistributor.Load32(0x14) & 4) != 0 && attempt++ < PollLimit)
			Native.Yield();

		if ((redistributor.Load32(0x14) & 4) != 0)
		{
			Debug.WriteLine("M1 E gic redistributor.wake-timeout arch=arm64");
			Debug.Fatal();
		}

		var sgi = redistributor + GicRedistributorSgiOffset;
		var timerMask = 1u << (int)PhysicalTimerInterrupt;
		sgi.Store32(0x80, sgi.Load32(0x80) | timerMask);
		sgi.Store32(0x100, timerMask);
		sgi.Store8(0x400 + (int)PhysicalTimerInterrupt, 0xA0);
		Native.SetPhysicalTimerControl(0);
		Native.Dsb();
		Native.ConfigureGicCpuInterface();
	}

	internal static void ConfigureSchedulerTimer()
	{
		var frequency = Native.ReadCounterFrequency();
		if (frequency < 100 || frequency / 100 > uint.MaxValue)
		{
			Debug.WriteLine("M1 E gic timer.frequency-invalid arch=arm64 frequency=", frequency);
			Debug.Fatal();
		}

		timerTicks = (uint)(frequency / 100);
		Native.SetPhysicalTimerValue(timerTicks);
		Native.SetPhysicalTimerControl(1);
	}

	internal static void EnableIRQ(byte irq)
	{
		var interrupt = irq;
		if (interrupt < 32)
		{
			var sgi = FindCurrentRedistributor() + GicRedistributorSgiOffset;
			var mask = 1u << interrupt;
			sgi.Store32(0x80, sgi.Load32(0x80) | mask);
			sgi.Store8(0x400 + interrupt, 0xA0);
			sgi.Store32(0x100, mask);
		}
		else
		{
			var offset = 0x100u + (uint)(interrupt / 32) * 4;
			distributor.Store8(0x400 + interrupt, 0xA0);
			distributor.Store32(offset, 1u << (interrupt % 32));
		}
	}

	internal static void DisableIRQ(byte irq)
	{
		var interrupt = irq;
		if (interrupt < 32)
		{
			var sgi = FindCurrentRedistributor() + GicRedistributorSgiOffset;
			sgi.Store32(0x180, 1u << interrupt);
		}
		else
		{
			var offset = 0x180u + (uint)(interrupt / 32) * 4;
			distributor.Store32(offset, 1u << (interrupt % 32));
		}
	}

	internal static int GetDeviceIRQ(uint interrupt) => interrupt < 256 ? (int)interrupt : -1;

	internal static uint SaveAndDisableInterrupts()
	{
		var state = (uint)Native.ReadDaif();
		Native.DisableInterrupts();
		return state;
	}

	internal static void RestoreInterrupts(uint state) => Native.WriteDaif(state);

	internal static void Enable() => Native.EnableInterrupts();

	internal static void Disable() => Native.DisableInterrupts();

	internal static void Dispatch(Pointer context)
	{
		var vector = context.Load64(248);
		if ((vector & 3) == 0)
		{
			var syndrome = context.Load64(264);
			var exceptionClass = (syndrome >> 26) & 0x3F;
			if (exceptionClass == 0x15)
			{
				switch (syndrome & 0xFFFF)
				{
					case 0:
						BareMetal.Scheduler.ClockInterrupt(context);
						return;
					case 1:
						BareMetal.Scheduler.YieldCurrentThread(context);
						return;
					case 2:
						BareMetal.Scheduler.TerminateCurrentThread(context);
						return;
					case 3:
						BareMetal.Scheduler.SystemCall(context, new Pointer(context.Load64(0)));
						return;
				}
			}

			WriteException(context, vector);
			Debug.Fatal();
		}

		if ((vector & 3) != 1)
		{
			WriteException(context, vector);
			Debug.Fatal();
		}

		var interrupt = (uint)Native.ReadInterruptAcknowledge();
		if (interrupt >= SpuriousInterruptLimit)
			return;

		if (interrupt == PhysicalTimerInterrupt)
		{
			if (timerTicks != 0)
				Native.SetPhysicalTimerValue(timerTicks);
			Native.MsrIccEoir1El1(interrupt);
			BareMetal.Scheduler.ClockInterrupt(context);
			return;
		}

		handler?.Invoke(interrupt, 0);
		InterruptManager.ProcessInterrupt(interrupt, 0);
		Native.MsrIccEoir1El1(interrupt);
	}

	private static void WriteException(Pointer context, ulong vector)
	{
		Debug.Write("M1 E arm64.exception vector=0x");
		Debug.Write(new Hex8(vector));
		Debug.Write(" esr=0x");
		Debug.Write(new Hex8(context.Load64(264)));
		Debug.Write(" far=0x");
		Debug.Write(new Hex8(context.Load64(272)));
		Debug.Write(" elr=0x");
		Debug.Write(new Hex8(context.Load64(280)));
		Debug.WriteLine();
	}

	private static uint GetCurrentAffinity()
	{
		var mpidr = Native.MrsMpidrEl1();
		return (uint)(((mpidr >> 32) & 0xFF) << 24 | (mpidr & 0xFFFFFF));
	}

	private static Pointer FindCurrentRedistributor()
	{
		var mpidr = Native.MrsMpidrEl1();
		var affinity = GetCurrentAffinity();
		var redistributor = new Pointer(GicRedistributorAddress);

		for (var index = 0u; index < 256; index++)
		{
			var typer = redistributor.Load64(8);
			if ((uint)(typer >> 32) == affinity)
				return redistributor;

			if ((typer & (1UL << 4)) != 0)
				break;

			redistributor += GicRedistributorStride;
		}

		Debug.WriteLine("M1 E gic redistributor.not-found arch=arm64 mpidr=0x", new Hex8(mpidr));
		Debug.Fatal();
		return Pointer.Zero;
	}
}
