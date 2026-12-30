// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

[NoSafePoint]
public static class LocalAPIC
{
	public const uint IA32_APIC_BASE_MSR = 0x1B;
	public const uint IA32_APIC_BASE_MSR_X2APIC = 1 << 10;
	public const uint IA32_APIC_BASE_MSR_ENABLE = 0x800;

	public const uint SpuriousVector = 0xFF;
	public const uint EOI = 0xB0;
	public const uint ICR_LOW = 0x300;
	public const uint ICR_HIGH = 0x310;
	public const uint LVT_LINT0 = 0x350;
	public const uint LVT_LINT1 = 0x360;
	public const uint LVT_MASK = 1 << 16;
	private const uint LvtDynamicBits = (1u << 12) | (1u << 14);
	private const uint PicExtIntLint0 = 0x8700;
	private const uint NmiLint1 = 0x8400;
	public const uint ICR_DELIVERY_PENDING = 1 << 12;
	public const uint IPI_DELIVERY_MODE_INIT = 5 << 8;
	public const uint IPI_DELIVERY_MODE_STARTUP = 6 << 8;
	public const uint IPI_LEVEL_ASSERT = 1 << 14;
	public const uint IPI_TRIGGER_LEVEL = 1 << 15;

	public const uint CPUID_FEAT_EDX_APIC = 1 << 9;

	internal static Pointer Pointer { get; private set; }

	internal static bool IsInitialized { get; private set; }

	private static uint lint0Routing;
	private static uint lint1Routing;
	private static int schedulerTimerCount;
	private static ulong microvmSavedBase;
	private static uint microvmSavedSpurious;
	private static uint microvmSavedLint0;
	private static uint microvmSavedLint1;
	private static uint microvmSavedTimer;
	private static bool microvmStateSaved;

	internal static void CalibrateSchedulerTimer()
	{
		System.Threading.Interlocked.Exchange(ref schedulerTimerCount, 0);
		const uint timer = 0x320;
		const uint initialCount = 0x380;
		const uint currentCount = 0x390;
		const uint divide = 0x3E0;
		if (!IsInitialized || !IsAttachmentValid() || (ReadRegister(timer) & LVT_MASK) == 0)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.timer_calibration_unavailable");
			Debug.Fatal();
		}

		var state = InterruptState.SaveAndDisable();
		var savedTimer = ReadRegister(timer);
		var savedDivide = ReadRegister(divide);
		var savedCount = ReadRegister(initialCount);
		uint elapsed;
		try
		{
			WriteRegister(timer, LVT_MASK | InterruptVector.SchedulerTimer);
			WriteRegister(divide, 3);
			WriteRegister(initialCount, uint.MaxValue);
			if (!ApStartupTimer.Delay(ApStartupTimer.TenMilliseconds))
			{
				Debug.WriteLineM1("E", "interrupt", "x86_apic.reference_timer_failed");
				Debug.Fatal();
			}
			elapsed = uint.MaxValue - ReadRegister(currentCount);
		}
		finally
		{
			WriteRegister(initialCount, 0);
			WriteRegister(timer, savedTimer);
			WriteRegister(divide, savedDivide);
			WriteRegister(initialCount, savedCount);
			InterruptState.Restore(state);
		}
		if (elapsed == 0 || elapsed > int.MaxValue)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.timer_calibration_invalid");
			Debug.Fatal();
		}
		System.Threading.Interlocked.Exchange(ref schedulerTimerCount, (int)elapsed);
	}

	internal static void StartSchedulerTimer()
	{
		var count = System.Threading.Interlocked.CompareExchange(ref schedulerTimerCount, 0, 0);
		if (count == 0 || !IsSecondaryProcessorAttachmentValid() || (ReadRegister(0x320) & LVT_MASK) == 0)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.ap_timer_unavailable");
			Debug.Fatal();
		}
		var spurious = ReadRegister(0xF0);
		if ((spurious & 0xFF) != SpuriousVector)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.ap_spurious_vector_incompatible");
			Debug.Fatal();
		}
		WriteRegister(0xF0, spurious | 0x100);
		WriteRegister(0x3E0, 3);
		WriteRegister(0x320, InterruptVector.SchedulerTimer | (1u << 17));
		WriteRegister(0x380, (uint)count);
	}

	internal static void InspectBootstrap()
	{
		if (!PageTable.TryGetVerifiedLocalApicMapping(out var mapping))
		{
			Debug.WriteLineM1("W", "interrupt", "x86_apic.bsp_mapping_unavailable");
			return;
		}

		Debug.WriteLineM1("D", "interrupt", "x86_apic.bsp.version", "value", mapping.Load32(0x30), "register", 0x30);
		Debug.WriteLineM1("D", "interrupt", "x86_apic.bsp.spurious", "value", mapping.Load32(0xF0), "register", 0xF0);
		Debug.WriteLineM1("D", "interrupt", "x86_apic.bsp.lint0", "value", mapping.Load32(0x350), "register", 0x350);
		Debug.WriteLineM1("D", "interrupt", "x86_apic.bsp.lint1", "value", mapping.Load32(0x360), "register", 0x360);
		Debug.WriteLineM1("I", "interrupt", "x86_apic.inspection.complete");
	}

	internal static bool IsSecondaryProcessorAttachmentValid()
	{
		if (!IsInitialized || !PageTable.TryGetVerifiedLocalApicMapping(out var mapping) ||
			mapping != Pointer || !CheckAPIC() || !MSR.HasMSR())
			return false;

		var apicBase = MSR.GetMSR(IA32_APIC_BASE_MSR);
		const uint bsp = 1u << 8;
		const ulong addressMask = 0xFFFFF000UL;
		return (apicBase & (IA32_APIC_BASE_MSR_ENABLE | IA32_APIC_BASE_MSR_X2APIC | bsp)) == IA32_APIC_BASE_MSR_ENABLE &&
			(apicBase >> 32) == 0 && (apicBase & addressMask) == mapping.ToUInt32();
	}

	internal static void Setup(Pointer ptr)
	{
		IsInitialized = false;
		System.Threading.Interlocked.Exchange(ref schedulerTimerCount, 0);
		Pointer = Pointer.Zero;

		if (!PageTable.TryGetVerifiedLocalApicMapping(out var mapping) || ptr != mapping || !CheckAPIC() || !MSR.HasMSR())
		{
			Debug.WriteLineM1("W", "interrupt", "x86_apic.attachment_unavailable");
			return;
		}

		var apicBase = MSR.GetMSR(IA32_APIC_BASE_MSR);
		const uint bsp = 1u << 8;
		const ulong addressMask = 0xFFFFF000UL;
		if ((apicBase & (IA32_APIC_BASE_MSR_ENABLE | IA32_APIC_BASE_MSR_X2APIC | bsp)) != (IA32_APIC_BASE_MSR_ENABLE | bsp) ||
			(apicBase >> 32) != 0 || (apicBase & addressMask) != mapping.ToUInt32() ||
			(mapping.Load32(0x20) >> 24) != ProcessorTopology.BootstrapApicId)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.bsp_configuration_changed");
			return;
		}

		var spurious = mapping.Load32(0xF0);
		if ((spurious & 0x1FF) != (0x100 | SpuriousVector))
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.spurious_configuration_incompatible");
			return;
		}

		var lint0 = mapping.Load32(LVT_LINT0) & ~LvtDynamicBits;
		var lint1 = mapping.Load32(LVT_LINT1) & ~LvtDynamicBits;
		if (((lint0 & LVT_MASK) == 0 && lint0 != PicExtIntLint0) ||
			((lint1 & LVT_MASK) == 0 && lint1 != NmiLint1))
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.lint_routing_incompatible");
			return;
		}

		lint0Routing = lint0;
		lint1Routing = lint1;
		Pointer = mapping;
		IsInitialized = true;
		Debug.WriteLine("x86.LocalAPIC: attached to existing BSP configuration; firmware routing unchanged");
		Debug.WriteLineM1("I", "interrupt", "x86_apic.attached");
	}

	internal static bool SetupMicrovm(Pointer ptr)
	{
		IsInitialized = false;
		Pointer = Pointer.Zero;
		if (!PageTable.TryGetVerifiedLocalApicMapping(out var mapping) || ptr != mapping || !CheckAPIC() || !MSR.HasMSR())
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.microvm_mapping_unavailable");
			return false;
		}

		var apicBase = MSR.GetMSR(IA32_APIC_BASE_MSR);
		const ulong addressMask = 0xFFFFF000UL;
		if ((apicBase & IA32_APIC_BASE_MSR_X2APIC) != 0 || (apicBase >> 32) != 0 || (apicBase & addressMask) != mapping.ToUInt32())
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.microvm_base_mismatch");
			return false;
		}

		var apicId = mapping.Load32(0x20) >> 24;
		if (apicId != Native.CpuIdEBX(1, 0) >> 24)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.microvm_id_mismatch");
			return false;
		}

		Pointer = mapping;
		var state = InterruptState.SaveAndDisable();
		var savedBase = apicBase;
		var savedSpurious = ReadRegister(0xF0);
		var savedLint0 = ReadRegister(LVT_LINT0);
		var savedLint1 = ReadRegister(LVT_LINT1);
		var savedTimer = ReadRegister(0x320);
		microvmSavedBase = savedBase;
		microvmSavedSpurious = savedSpurious;
		microvmSavedLint0 = savedLint0;
		microvmSavedLint1 = savedLint1;
		microvmSavedTimer = savedTimer;
		microvmStateSaved = true;
		try
		{
			if ((apicBase & IA32_APIC_BASE_MSR_ENABLE) == 0)
			{
				MSR.SetMSR(IA32_APIC_BASE_MSR, (uint)(apicBase | IA32_APIC_BASE_MSR_ENABLE), (uint)(apicBase >> 32));
				apicBase = MSR.GetMSR(IA32_APIC_BASE_MSR);
			}
			if ((apicBase & IA32_APIC_BASE_MSR_ENABLE) == 0 || (apicBase & IA32_APIC_BASE_MSR_X2APIC) != 0 || (apicBase & addressMask) != mapping.ToUInt32())
			{
				Debug.WriteLineM1("E", "interrupt", "x86_apic.microvm_enable_failed");
				return false;
			}

			WriteRegister(0xF0, SpuriousVector);
			WriteRegister(LVT_LINT0, LVT_MASK);
			WriteRegister(LVT_LINT1, LVT_MASK);
			WriteRegister(0x320, LVT_MASK);
			WriteRegister(0xF0, SpuriousVector | 0x100);
			if ((ReadRegister(0xF0) & 0x1FF) != (SpuriousVector | 0x100) ||
				(ReadRegister(LVT_LINT0) & LVT_MASK) == 0 || (ReadRegister(LVT_LINT1) & LVT_MASK) == 0 || (ReadRegister(0x320) & LVT_MASK) == 0)
			{
				Debug.WriteLineM1("E", "interrupt", "x86_apic.microvm_readback_failed");
				return false;
			}

			lint0Routing = ReadRegister(LVT_LINT0);
			lint1Routing = ReadRegister(LVT_LINT1);
			IsInitialized = true;
			Debug.WriteLineM1("I", "interrupt", "x86_apic.microvm_ready", "apic_id", (ulong)apicId);
			return true;
		}
		finally
		{
			if (!IsInitialized)
			{
				WriteRegister(0xF0, savedSpurious);
				WriteRegister(LVT_LINT0, savedLint0);
				WriteRegister(LVT_LINT1, savedLint1);
				WriteRegister(0x320, savedTimer);
				MSR.SetMSR(IA32_APIC_BASE_MSR, (uint)savedBase, (uint)(savedBase >> 32));
				Pointer = Pointer.Zero;
			}
			InterruptState.Restore(state);
		}
	}

	internal static void RollbackMicrovm()
	{
		IsInitialized = false;
		if (microvmStateSaved && !Pointer.IsNull)
		{
			var state = InterruptState.SaveAndDisable();
			try
			{
				WriteRegister(0xF0, microvmSavedSpurious);
				WriteRegister(LVT_LINT0, microvmSavedLint0);
				WriteRegister(LVT_LINT1, microvmSavedLint1);
				WriteRegister(0x320, microvmSavedTimer);
				MSR.SetMSR(IA32_APIC_BASE_MSR, (uint)microvmSavedBase, (uint)(microvmSavedBase >> 32));
			}
			finally
			{
				InterruptState.Restore(state);
			}
		}
		microvmStateSaved = false;
		Pointer = Pointer.Zero;
	}

	internal static void BroadcastFixedVector(byte vector)
	{
		if (!IsInitialized)
			return;

		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			if (!ProcessorTopology.IsEnabled(index) || ProcessorTopology.IsX2Apic(index))
				continue;

			var apicId = ProcessorTopology.GetApicId(index);
			if (apicId != ProcessorTopology.BootstrapApicId)
				TrySendIpi((byte)apicId, vector);
		}
	}

	internal static bool TrySendShootdown(byte destinationApicId) => TrySendRuntimeIpi(destinationApicId, InterruptVector.TlbShootdown);

	internal static bool TrySendReschedule(byte destinationApicId) => TrySendRuntimeIpi(destinationApicId, InterruptVector.Reschedule);

	private static bool TrySendRuntimeIpi(byte destinationApicId, uint vector)
	{
		if (!IsInitialized || destinationApicId == byte.MaxValue ||
			(vector != InterruptVector.TlbShootdown && vector != InterruptVector.Reschedule) ||
			(!IsAttachmentValid() && !IsSecondaryProcessorAttachmentValid()) ||
			(ReadRegister(0xF0) & 0x1FF) != (0x100 | SpuriousVector))
			return false;

		if (!WaitForShootdownDelivery())
			return false;
		WriteRegister(ICR_HIGH, (uint)destinationApicId << 24);
		WriteRegister(ICR_LOW, vector);
		return WaitForShootdownDelivery();
	}

	private static bool WaitForShootdownDelivery()
	{
		for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
		{
			if ((ReadRegister(ICR_LOW) & ICR_DELIVERY_PENDING) == 0)
				return true;
			Native.Pause();
		}
		return false;
	}

	internal static bool TrySendIpi(byte destinationApicId, uint command)
	{
		if (!IsInitialized)
			return false;

		if (!ProcessorTopology.TrampolinePageOwnershipVerified)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.trampoline_ownership_unverified");
			return false;
		}

		if (!IsAttachmentValid())
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.attachment_changed");
			IsInitialized = false;
			Pointer = Pointer.Zero;
			return false;
		}

		if (!TryGetDestinationCandidate(destinationApicId, out var candidate) ||
			!ProcessorTopology.TrampolinePageMappingVerified || !PageTable.IsTrampolineCandidateMappingVerified(candidate) ||
			!IsSupportedIpiCommand(command, candidate) || !WaitForIpiDelivery())
			return false;

		WriteRegister(ICR_HIGH, (uint)destinationApicId << 24);
		WriteRegister(ICR_LOW, command);

		return WaitForIpiDelivery();
	}

	private static bool IsAttachmentValid()
	{
		if (!PageTable.TryGetVerifiedLocalApicMapping(out var mapping) || mapping != Pointer || !CheckAPIC() || !MSR.HasMSR())
			return false;

		var apicBase = MSR.GetMSR(IA32_APIC_BASE_MSR);
		const uint bsp = 1u << 8;
		const ulong addressMask = 0xFFFFF000UL;
		if ((apicBase & (IA32_APIC_BASE_MSR_ENABLE | IA32_APIC_BASE_MSR_X2APIC | bsp)) != (IA32_APIC_BASE_MSR_ENABLE | bsp) ||
			(apicBase >> 32) != 0 || (apicBase & addressMask) != mapping.ToUInt32() ||
			(mapping.Load32(0x20) >> 24) != ProcessorTopology.BootstrapApicId)
			return false;

		return (mapping.Load32(0xF0) & 0x1FF) == (0x100 | SpuriousVector) &&
			(mapping.Load32(LVT_LINT0) & ~LvtDynamicBits) == lint0Routing &&
			(mapping.Load32(LVT_LINT1) & ~LvtDynamicBits) == lint1Routing;
	}

	private static bool TryGetDestinationCandidate(byte destinationApicId, out Pointer candidate)
	{
		candidate = Pointer.Zero;
		if (destinationApicId == byte.MaxValue || destinationApicId == ProcessorTopology.BootstrapApicId)
			return false;

		for (var index = 0; index < ProcessorTopology.Count; index++)
		{
			if (ProcessorTopology.IsEnabled(index) && !ProcessorTopology.IsX2Apic(index) &&
				ProcessorTopology.GetApicId(index) == destinationApicId)
			{
				candidate = ProcessorTopology.GetTrampolineCandidate(index);
				var page = candidate.ToUInt32();
				return page >= 0x1000 && page <= 0xFF000 && (page & 0xFFF) == 0;
			}
		}

		return false;
	}

	private static bool IsSupportedIpiCommand(uint command, Pointer candidate)
	{
		return command == (IPI_DELIVERY_MODE_INIT | IPI_LEVEL_ASSERT | IPI_TRIGGER_LEVEL) ||
			command == IPI_DELIVERY_MODE_INIT ||
			command == InterruptVector.GcStop ||
			command == InterruptVector.Reschedule ||
			command == InterruptVector.TlbShootdown ||
			command == (IPI_DELIVERY_MODE_STARTUP | (candidate.ToUInt32() >> 12));
	}

	private static bool WaitForIpiDelivery()
	{
		var timer = new ApStartupTimer();
		if (!timer.Start(ApStartupTimer.TenMilliseconds))
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.ipi_timer_unavailable");
			return false;
		}

		var delivered = false;
		for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
		{
			if ((ReadRegister(ICR_LOW) & ICR_DELIVERY_PENDING) == 0)
			{
				delivered = true;
				break;
			}
			if (timer.HasElapsed())
				break;

			Native.Pause();
		}

		timer.Stop();
		if (!delivered)
			Debug.WriteLineM1("E", "interrupt", "x86_apic.ipi_timeout");
		return delivered;
	}

	internal static bool CheckAPIC()
	{
		var eax = Native.CpuIdEAX(1, 0);
		var edx = Native.CpuIdEDX(1, 0);

		return (edx & CPUID_FEAT_EDX_APIC) != 0;
	}

	private static uint ReadRegister(uint reg)
	{
		return Pointer.Load32(reg);
	}

	private static void WriteRegister(uint reg, uint value)
	{
		Pointer.Store32(reg, value);
	}

	internal static void SendEndOfInterrupt()
	{
		if (!IsInitialized)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_apic.acknowledgement_before_setup");
			Debug.Fatal();
		}

		WriteRegister(EOI, 0);
	}
}
