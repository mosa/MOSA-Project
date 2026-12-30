// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
internal static class ApIpiProbe
{
	internal const uint Vector = InterruptVector.WakeupIpi;
	private const int PollLimit = 20000000;
	private static Pointer mapping;
	private static int targetId;
	private static int armed;
	private static int ready;
	private static int received;
	private static int finish;
	private static int failed;
	private static bool delayInterrupts;
	private static bool injectUnmaskedLvt;
	private static bool injectCleanupFailure;
	private static bool testTimer;
	private static int timerArmed;
	private static int timerReceived;
	private static int releaseInterrupts;
	private static int sent;
	private static Pointer tlbAddress;
	private static Pointer tlbReplacement;
	internal const uint TlbOldValue = 0x13572468;
	internal const uint TlbNewValue = 0x24681357;

	internal static bool IsArmed => Interlocked.CompareExchange(ref armed, 0, 0) != 0;

	internal static bool IsTimerArmed => Interlocked.CompareExchange(ref timerArmed, 0, 0) != 0;

	internal static bool Prepare(Pointer apicMapping, uint id, bool delayTargetInterrupts, bool injectPreflightFailure, bool injectCleanup,
		Pointer probeAddress, Pointer replacement, bool timerProbe)
	{
		if (apicMapping.IsNull || id >= 255 || Interlocked.CompareExchange(ref armed, 0, 0) != 0)
			return false;
		var bspId = (uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF;
		Native.Invlpg(apicMapping.ToUInt64());
		if (id == bspId || apicMapping.Load32(0x20) >> 24 != bspId ||
			(apicMapping.Load32(0xF0) & 0x100) == 0 || (apicMapping.Load32(0x300) & (1u << 12)) != 0)
			return false;
		mapping = apicMapping;
		targetId = (int)id;
		delayInterrupts = delayTargetInterrupts;
		injectUnmaskedLvt = injectPreflightFailure;
		injectCleanupFailure = injectCleanup;
		testTimer = timerProbe;
		tlbAddress = probeAddress;
		tlbReplacement = replacement;
		Interlocked.Exchange(ref timerArmed, 0);
		Interlocked.Exchange(ref timerReceived, 0);
		Interlocked.Exchange(ref sent, 0);
		Interlocked.Exchange(ref releaseInterrupts, 0);
		Interlocked.Exchange(ref ready, 0);
		Interlocked.Exchange(ref received, 0);
		Interlocked.Exchange(ref finish, 0);
		Interlocked.Exchange(ref failed, 0);
		Interlocked.Exchange(ref armed, 1);
		return true;
	}

	internal static bool RunTarget(ulong containmentIdtr)
	{
		var apic = mapping;
		var id = (uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF;
		if (Interlocked.CompareExchange(ref armed, 0, 0) != 1 || id != (uint)targetId ||
			apic.IsNull || containmentIdtr == 0 || !LocalAPIC.IsSecondaryProcessorQuiescent(apic))
		{
			Interlocked.Exchange(ref failed, 1);
			return false;
		}
		if (injectUnmaskedLvt)
		{
			Interlocked.Exchange(ref failed, LocalAPIC.IsSecondaryProcessorQuiescent(apic, true) ? 1 : 2);
			return false;
		}
		const ulong requiredFeatures = (1UL << 24) | (1UL << 25) | (1UL << 26);
		if ((Native.CpuIdRDX(1, 0) & requiredFeatures) != requiredFeatures)
		{
			Interlocked.Exchange(ref failed, 1);
			return false;
		}
		SSE.Setup();
		if (!IDT.SetupProcessor())
		{
			Interlocked.Exchange(ref failed, 1);
			return false;
		}
		var originalSpurious = apic.Load32(0xF0);
		apic.Store32(0xF0, originalSpurious | 0x100);
		if ((apic.Load32(0xF0) & 0x1FF) != 0x1FF)
		{
			apic.Store32(0xF0, originalSpurious);
			if (apic.Load32(0xF0) != originalSpurious || !LocalAPIC.IsSecondaryProcessorQuiescent(apic))
				StopTarget();
			Native.Lidt(containmentIdtr);
			Interlocked.Exchange(ref failed, 1);
			return false;
		}
		if (!tlbAddress.IsNull && tlbAddress.Load32() != TlbOldValue)
		{
			apic.Store32(0xF0, originalSpurious);
			if (apic.Load32(0xF0) != originalSpurious || !LocalAPIC.IsSecondaryProcessorQuiescent(apic))
				StopTarget();
			Native.Lidt(containmentIdtr);
			Interlocked.Exchange(ref failed, 1);
			return false;
		}
		if (!delayInterrupts)
			Native.Sti();
		Interlocked.Exchange(ref ready, 1);
		if (delayInterrupts)
		{
			while (Interlocked.CompareExchange(ref releaseInterrupts, 0, 0) == 0)
				Native.Pause();
			Native.Sti();
		}
		// Only the sender can release the target, after every IPI is acknowledged.
		// If the sender fails, retain the shared IDT and mapping for a late delivery.
		while (Interlocked.CompareExchange(ref finish, 0, 0) == 0)
			Native.Pause();
		Native.Cli();
		var completed = Interlocked.CompareExchange(ref finish, 0, 0) == 1 &&
			Interlocked.CompareExchange(ref received, 0, 0) == 2 &&
			Interlocked.CompareExchange(ref failed, 0, 0) == 0 &&
			(apic.Load32(0x170) & (1u << (int)(Vector & 31))) == 0 &&
			(apic.Load32(0x270) & (1u << (int)(Vector & 31))) == 0;
		if (!completed)
			StopTarget();
		if (injectCleanupFailure)
			StopTarget(3);
		if (testTimer && !TestOneShotTimer(apic))
			StopTarget();
		apic.Store32(0xF0, originalSpurious);
		if (apic.Load32(0xF0) != originalSpurious || !LocalAPIC.IsSecondaryProcessorQuiescent(apic))
			StopTarget();
		Native.Lidt(containmentIdtr);
		return true;
	}

	private static void StopTarget(int failure = 1)
	{
		Native.Cli();
		Interlocked.Exchange(ref failed, failure);
		while (true)
			Native.Hlt();
	}

	private static bool TestOneShotTimer(Pointer apic)
	{
		var lvt = apic.Load32(0x320);
		var divide = apic.Load32(0x3E0);
		if ((lvt & (1u << 16)) == 0 || (lvt & (3u << 17)) != 0 || apic.Load32(0x380) != 0 || apic.Load32(0x390) != 0 ||
			!LocalAPIC.TryCalibrateSchedulerTimer(apic, Vector, out var count))
			return false;
		Interlocked.Exchange(ref timerArmed, 1);
		apic.Store32(0x3E0, 3);
		apic.Store32(0x320, Vector);
		var start = FirmwarePerformanceTimer.ReadCounter();
		apic.Store32(0x380, count);
		Native.Sti();
		for (var attempt = 0; attempt < PollLimit && Interlocked.CompareExchange(ref timerReceived, 0, 0) == 0; attempt++)
			Native.Pause();
		Native.Cli();
		var elapsed = (FirmwarePerformanceTimer.ReadCounter() - start) & FirmwarePerformanceTimer.CounterMask;
		apic.Store32(0x380, 0);
		apic.Store32(0x320, lvt | (1u << 16));
		var complete = elapsed >= (FirmwarePerformanceTimer.Frequency * 8 / 1000) &&
			Interlocked.CompareExchange(ref timerReceived, 0, 0) == 1 &&
			Interlocked.CompareExchange(ref failed, 0, 0) == 0 &&
			(apic.Load32(0x170) & (1u << (int)(Vector & 31))) == 0 &&
			(apic.Load32(0x270) & (1u << (int)(Vector & 31))) == 0;
		if (!complete)
			return false;
		Interlocked.Exchange(ref timerArmed, 0);
		apic.Store32(0x3E0, divide);
		apic.Store32(0x320, lvt);
		return apic.Load32(0x320) == lvt && apic.Load32(0x3E0) == divide && apic.Load32(0x390) == 0;
	}

	internal static bool Send(bool injectFailure)
	{
		for (var attempt = 0; attempt < PollLimit; attempt++)
		{
			if (Interlocked.CompareExchange(ref failed, 0, 0) != 0)
				return false;
			if (Interlocked.CompareExchange(ref ready, 0, 0) == 1)
				break;
			Native.Pause();
		}
		if (Interlocked.CompareExchange(ref ready, 0, 0) != 1)
			return false;
		if (!tlbAddress.IsNull)
			PageTable.RemapSecondaryTlbProbe(tlbAddress, tlbReplacement);
		for (var expected = 1; expected <= 2; expected++)
		{
			if (!WaitForDelivery())
				return false;
			mapping.Store32(0x310, (uint)targetId << 24);
			Interlocked.Increment(ref sent);
			mapping.Store32(0x300, Vector);
			if (!WaitForDelivery())
				return false;
			var limit = delayInterrupts ? 10000 : PollLimit;
			for (var attempt = 0; attempt < limit && Interlocked.CompareExchange(ref received, 0, 0) < expected; attempt++)
			{
				if (Interlocked.CompareExchange(ref failed, 0, 0) != 0)
					return false;
				Native.Pause();
			}
			if (delayInterrupts && expected == 1 && Interlocked.CompareExchange(ref received, 0, 0) == 0)
			{
				Debug.WriteLine("x64.AP: IPI acknowledgement timed out before delayed delivery");
				Debug.WriteLineM1("E", "smp", "probe.ipi_acknowledgement_timeout");
				Interlocked.Exchange(ref releaseInterrupts, 1);
				for (var attempt = 0; attempt < PollLimit && Interlocked.CompareExchange(ref received, 0, 0) == 0; attempt++)
					Native.Pause();
				if (Interlocked.CompareExchange(ref received, 0, 0) == 1 && Interlocked.CompareExchange(ref failed, 0, 0) == 0)
				{
					Debug.WriteLine("x64.AP: delayed IPI acknowledged after timeout");
					Debug.WriteLineM1("W", "smp", "probe.ipi_acknowledged_late");
				}
				return false;
			}
			if (Interlocked.CompareExchange(ref received, 0, 0) != expected || Interlocked.CompareExchange(ref failed, 0, 0) != 0)
				return false;
			if (injectFailure && expected == 1)
			{
				Debug.WriteLine("x64.AP: IPI first acknowledgement observed");
				Debug.WriteLineM1("I", "smp", "probe.ipi_first_acknowledgement");
				return false;
			}
		}
		Interlocked.Exchange(ref finish, 1);
		return true;
	}

	internal static void HandleInterrupt()
	{
		var id = (uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF;
		if (Interlocked.CompareExchange(ref armed, 0, 0) != 1 || id != (uint)targetId || mapping.IsNull)
		{
			Debug.WriteLine("x64.AP: unexpected IPI probe interrupt");
			Debug.WriteLineM1("E", "smp", "probe.ipi_interrupt_unexpected");
			Debug.Fatal();
		}
		if (Interlocked.CompareExchange(ref timerArmed, 0, 0) != 0)
		{
			mapping.Store32(0xB0, 0);
			if (Interlocked.Increment(ref timerReceived) != 1)
				Interlocked.Exchange(ref failed, 1);
			return;
		}
		if (!tlbAddress.IsNull)
		{
			Native.Invlpg(tlbAddress.ToUInt64());
			if (tlbAddress.Load32() != TlbNewValue)
				Interlocked.Exchange(ref failed, 4);
		}
		mapping.Store32(0xB0, 0);
		if (Interlocked.Increment(ref received) > 2)
			Interlocked.Exchange(ref failed, 1);
	}

	internal static bool PreflightFailureObserved() => Interlocked.CompareExchange(ref failed, 0, 0) == 2 &&
		Interlocked.CompareExchange(ref ready, 0, 0) == 0 && Interlocked.CompareExchange(ref sent, 0, 0) == 0;

	internal static bool CleanupFailureObserved() => Interlocked.CompareExchange(ref failed, 0, 0) == 3 &&
		Interlocked.CompareExchange(ref received, 0, 0) == 2 && Interlocked.CompareExchange(ref finish, 0, 0) == 1;

	internal static bool TlbFailureObserved() => Interlocked.CompareExchange(ref failed, 0, 0) == 4 &&
		Interlocked.CompareExchange(ref received, 0, 0) == 1 && Interlocked.CompareExchange(ref sent, 0, 0) == 1;

	internal static int SentCount => Interlocked.CompareExchange(ref sent, 0, 0);

	internal static int ReceivedCount => Interlocked.CompareExchange(ref received, 0, 0);

	internal static bool Complete()
	{
		var valid = Interlocked.CompareExchange(ref received, 0, 0) == 2 &&
			(!testTimer || Interlocked.CompareExchange(ref timerReceived, 0, 0) == 1) &&
			Interlocked.CompareExchange(ref failed, 0, 0) == 0 && Interlocked.CompareExchange(ref finish, 0, 0) == 1;
		if (valid)
			Interlocked.Exchange(ref armed, 0);
		return valid;
	}

	private static bool WaitForDelivery()
	{
		for (var attempt = 0; attempt < PollLimit; attempt++)
		{
			if ((mapping.Load32(0x300) & (1u << 12)) == 0)
				return true;
			Native.Pause();
		}
		return false;
	}

	}
