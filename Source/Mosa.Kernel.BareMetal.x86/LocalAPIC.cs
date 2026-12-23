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

	internal static void CalibrateSchedulerTimer()
	{
		System.Threading.Interlocked.Exchange(ref schedulerTimerCount, 0);
		const uint timer = 0x320;
		const uint initialCount = 0x380;
		const uint currentCount = 0x390;
		const uint divide = 0x3E0;
		if (!IsInitialized || !IsAttachmentValid() || (ReadRegister(timer) & LVT_MASK) == 0)
		{
			Debug.WriteLine("x86.LocalAPIC: scheduler timer calibration unavailable");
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
				Debug.WriteLine("x86.LocalAPIC: scheduler calibration reference timer failed");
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
			Debug.WriteLine("x86.LocalAPIC: invalid scheduler timer calibration");
			Debug.Fatal();
		}
		System.Threading.Interlocked.Exchange(ref schedulerTimerCount, (int)elapsed);
	}

	internal static void StartSchedulerTimer()
	{
		var count = System.Threading.Interlocked.CompareExchange(ref schedulerTimerCount, 0, 0);
		if (count == 0 || !IsSecondaryProcessorAttachmentValid() || (ReadRegister(0x320) & LVT_MASK) == 0)
		{
			Debug.WriteLine("x86.LocalAPIC: AP scheduler timer unavailable or already owned");
			Debug.Fatal();
		}
		var spurious = ReadRegister(0xF0);
		if ((spurious & 0xFF) != SpuriousVector)
		{
			Debug.WriteLine("x86.LocalAPIC: incompatible AP spurious interrupt vector");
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
			Debug.WriteLine("x86.LocalAPIC: verified BSP mapping unavailable");
			return;
		}

		Debug.WriteLine("x86.LocalAPIC: BSP version: ", new Hex(mapping.Load32(0x30)));
		Debug.WriteLine("x86.LocalAPIC: BSP spurious vector register: ", new Hex(mapping.Load32(0xF0)));
		Debug.WriteLine("x86.LocalAPIC: BSP LINT0: ", new Hex(mapping.Load32(0x350)));
		Debug.WriteLine("x86.LocalAPIC: BSP LINT1: ", new Hex(mapping.Load32(0x360)));
		Debug.WriteLine("x86.LocalAPIC: inspection only; firmware routing unchanged");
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
			Debug.WriteLine("x86.LocalAPIC: verified BSP mapping or APIC support unavailable");
			return;
		}

		var apicBase = MSR.GetMSR(IA32_APIC_BASE_MSR);
		const uint bsp = 1u << 8;
		const ulong addressMask = 0xFFFFF000UL;
		if ((apicBase & (IA32_APIC_BASE_MSR_ENABLE | IA32_APIC_BASE_MSR_X2APIC | bsp)) != (IA32_APIC_BASE_MSR_ENABLE | bsp) ||
			(apicBase >> 32) != 0 || (apicBase & addressMask) != mapping.ToUInt32() ||
			(mapping.Load32(0x20) >> 24) != ProcessorTopology.BootstrapApicId)
		{
			Debug.WriteLine("x86.LocalAPIC: BSP APIC mode, base or ID changed");
			return;
		}

		var spurious = mapping.Load32(0xF0);
		if ((spurious & 0x1FF) != (0x100 | SpuriousVector))
		{
			Debug.WriteLine("x86.LocalAPIC: firmware spurious vector or software enable is incompatible");
			return;
		}

		var lint0 = mapping.Load32(LVT_LINT0) & ~LvtDynamicBits;
		var lint1 = mapping.Load32(LVT_LINT1) & ~LvtDynamicBits;
		if (((lint0 & LVT_MASK) == 0 && lint0 != PicExtIntLint0) ||
			((lint1 & LVT_MASK) == 0 && lint1 != NmiLint1))
		{
			Debug.WriteLine("x86.LocalAPIC: firmware LINT routing is incompatible with attachment; routing remains unchanged");
			return;
		}

		lint0Routing = lint0;
		lint1Routing = lint1;
		Pointer = mapping;
		IsInitialized = true;
		Debug.WriteLine("x86.LocalAPIC: attached to existing BSP configuration; firmware routing unchanged");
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

	internal static bool TrySendShootdown(byte destinationApicId)
	{
		if (!IsInitialized || destinationApicId == byte.MaxValue ||
			(!IsAttachmentValid() && !IsSecondaryProcessorAttachmentValid()) ||
			(ReadRegister(0xF0) & 0x1FF) != (0x100 | SpuriousVector))
			return false;

		if (!WaitForShootdownDelivery())
			return false;
		WriteRegister(ICR_HIGH, (uint)destinationApicId << 24);
		WriteRegister(ICR_LOW, InterruptVector.TlbShootdown);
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
			Debug.WriteLine("x86.LocalAPIC: refusing startup IPI; trampoline page ownership is not verified");
			return false;
		}

		if (!IsAttachmentValid())
		{
			Debug.WriteLine("x86.LocalAPIC: attachment changed; refusing IPI");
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
			command == InterruptVector.TlbShootdown ||
			command == (IPI_DELIVERY_MODE_STARTUP | (candidate.ToUInt32() >> 12));
	}

	private static bool WaitForIpiDelivery()
	{
		var timer = new ApStartupTimer();
		if (!timer.Start(ApStartupTimer.TenMilliseconds))
		{
			Debug.WriteLine("x86.LocalAPIC: IPI delivery timer unavailable");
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
			Debug.WriteLine("x86.LocalAPIC: IPI delivery timed out or timer stalled");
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
			Debug.WriteLine("x86.LocalAPIC: cannot acknowledge interrupt before initialization");
			Debug.Fatal();
		}

		WriteRegister(EOI, 0);
	}
}
