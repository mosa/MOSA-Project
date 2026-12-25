// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
public static class LocalAPIC
{
	public static bool TrySendWakeup(int processorSlot) => WakeupIpi.Send(processorSlot);

	public static int GetWakeupInterruptCount(int processorSlot) => WakeupIpi.GetHandledCount(processorSlot);

	internal static bool StartSchedulerTimer(Pointer mapping, uint count)
	{
		if (mapping.IsNull || count == 0 || !IsSecondaryProcessorQuiescent(mapping))
			return false;
		mapping.Store32(0xF0, mapping.Load32(0xF0) | 0x100);
		if ((mapping.Load32(0xF0) & 0x1FF) != 0x1FF)
			return false;
		mapping.Store32(0x3E0, 3);
		mapping.Store32(0x320, InterruptVector.SchedulerTimer | (1u << 17));
		mapping.Store32(0x380, count);
		return true;
	}

	internal static void SendEndOfInterrupt(Pointer mapping) => mapping.Store32(0xB0, 0);

	internal static bool ActivateSpuriousInterrupt(Pointer mapping)
	{
		if (mapping.IsNull)
			return false;
		var spurious = (mapping.Load32(0xF0) & ~0x1FFu) | 0x1FFu;
		mapping.Store32(0xF0, spurious);
		return (mapping.Load32(0xF0) & 0x1FF) == 0x1FF;
	}

	internal static bool IsSecondaryProcessorQuiescent(Pointer apic, bool injectUnmaskedTimer = false)
	{
		var version = apic.Load32(0x30);
		if (!LimineProcessorValidator.IsIpiProbeHeaderQuiescent(version, apic.Load32(0xF0), apic.Load32(0x80), apic.Load32(0xA0)))
			return false;
		var cmci = ((version >> 16) & 0xFF) == 6 ? apic.Load32(0x2F0) : 1u << 16;
		var timer = apic.Load32(0x320);
		if (injectUnmaskedTimer)
			timer &= ~(1u << 16);
		if (!LimineProcessorValidator.AreIpiProbeLvtsMasked(timer, apic.Load32(0x330),
			apic.Load32(0x340), apic.Load32(0x350), apic.Load32(0x360), apic.Load32(0x370), cmci))
			return false;
		for (var index = 0u; index < 8; index++)
		{
			if (apic.Load32(0x100 + index * 0x10) != 0 || apic.Load32(0x200 + index * 0x10) != 0)
				return false;
		}
		return true;
	}

	internal static bool TrySendShootdown(Pointer mapping, byte destinationApicId) =>
		TrySendFixed(mapping, destinationApicId, TlbShootdown.Vector);

	internal static bool TrySendFixed(Pointer mapping, uint destinationApicId, uint vector)
	{
		const uint pending = 1u << 12;
		var apicBase = MsrNativeMethods.ReadMsr(0x1B);
		if (mapping.IsNull || destinationApicId >= byte.MaxValue || vector < 32 || vector >= 255 ||
			(apicBase & 0xC00UL) != 0x800UL ||
			!PageTable.IsApicRangeProtected(apicBase & 0x000FFFFFFFFFF000UL, Page.Size) ||
			(mapping.Load32(0xF0) & 0x100) == 0 ||
			(mapping.Load32(0x20) >> 24) != ((Native.CpuIdRBX(1, 0) >> 24) & 0xFF))
			return false;
		for (var attempt = 0u; attempt < ApStartupTimer.PollLimit; attempt++)
		{
			if ((mapping.Load32(0x300) & pending) == 0)
			{
				mapping.Store32(0x310, destinationApicId << 24);
				mapping.Store32(0x300, vector);
				for (var wait = 0u; wait < ApStartupTimer.PollLimit; wait++)
				{
					if ((mapping.Load32(0x300) & pending) == 0)
						return true;
					Native.Pause();
				}
				return false;
			}
			Native.Pause();
		}
		return false;
	}

	internal static bool TryCalibrateSchedulerTimer(Pointer mapping, uint vector, out uint count)
	{
		count = 0;
		const uint timer = 0x320;
		const uint initialCount = 0x380;
		const uint currentCount = 0x390;
		const uint divide = 0x3E0;
		const uint masked = 1u << 16;
		if (mapping.IsNull || !FirmwarePerformanceTimer.IsAvailable)
			return false;

		var savedTimer = mapping.Load32(timer);
		var savedDivide = mapping.Load32(divide);
		if ((savedTimer & masked) == 0 || (savedTimer & (3u << 17)) != 0 ||
			mapping.Load32(initialCount) != 0 || mapping.Load32(currentCount) != 0)
			return false;

		mapping.Store32(timer, masked | vector);
		mapping.Store32(divide, 3);
		mapping.Store32(initialCount, uint.MaxValue);
		var elapsed = ApStartupTimer.Delay(ApStartupTimer.TenMilliseconds);
		var ticks = uint.MaxValue - mapping.Load32(currentCount);
		mapping.Store32(initialCount, 0);
		mapping.Store32(timer, savedTimer);
		mapping.Store32(divide, savedDivide);
		if (!elapsed || ticks == 0 || ticks > int.MaxValue || mapping.Load32(timer) != savedTimer ||
			mapping.Load32(divide) != savedDivide || mapping.Load32(currentCount) != 0)
			return false;
		count = ticks;
		return true;
	}

	public static bool TryInspectBootstrap(out ulong physicalAddress, out ulong pat)
	{
		physicalAddress = 0;
		pat = 0;
		const ulong msrFeature = 1UL << 5;
		const ulong apicFeature = 1UL << 9;
		const ulong patFeature = 1UL << 16;
		var features = Native.CpuIdRDX(1, 0);
		if ((features & (msrFeature | apicFeature | patFeature)) != (msrFeature | apicFeature | patFeature))
		{
			Debug.WriteLineM1("W", "interrupt", "x64_apic.features_unavailable");
			return false;
		}

		var apicBase = MsrNativeMethods.ReadMsr(0x1B);
		var address = apicBase & 0x000FFFFFFFFFF000UL;
		if ((apicBase & 0xD00UL) != 0x900UL || address == 0)
		{
			Debug.WriteLineM1("W", "interrupt", "x64_apic.bsp_unavailable");
			return false;
		}

		physicalAddress = address;
		pat = MsrNativeMethods.ReadMsr(0x277);
		return true;
	}

	public static bool TryInspectMtrr(out byte memoryType)
	{
		memoryType = 0;
		if (TryInspectBootstrap(out var physicalAddress, out _) && TryInspectMtrr(physicalAddress, out memoryType))
			return true;
		Debug.WriteLineM1("W", "interrupt", "x64_apic.mtrr_inspection_unavailable");
		return false;
	}

	internal static bool MatchesSecondaryMtrr(ulong expectedAddress, ulong expectedPat, byte expectedType)
	{
		const ulong required = (1UL << 5) | (1UL << 9) | (1UL << 16);
		if ((Native.CpuIdRDX(1, 0) & required) != required)
			return false;
		var apicBase = MsrNativeMethods.ReadMsr(0x1B);
		return (apicBase & 0xD00UL) == 0x800UL && (apicBase & 0x000FFFFFFFFFF000UL) == expectedAddress &&
			MsrNativeMethods.ReadMsr(0x277) == expectedPat &&
			TryInspectMtrr(expectedAddress, out var type) && type == expectedType;
	}

	internal static bool TestSecondaryRegisters(Pointer mapping, ulong root, ulong pagingMode, ulong physical, ulong pat, byte memoryType, uint expectedId, uint[] routing)
	{
		const ulong physicalMask = 0x000FFFFFFFFFF000UL;
		if (mapping.IsNull || root == 0 || routing == null || routing.Length != 7 || (Native.GetCR3() & physicalMask) != root ||
			(Native.GetCR4() & (1UL << 12)) != pagingMode || !MatchesSecondaryMtrr(physical, pat, memoryType))
			return false;
		Native.Invlpg(mapping.ToUInt64());
		var id = mapping.Load32(0x20);
		var version = mapping.Load32(0x30);
		if (!LimineProcessorValidator.MatchesApicRegisters(expectedId, id, version) || !LimineProcessorValidator.SupportsRoutingSnapshot(version))
			return false;
		routing[0] = mapping.Load32(0xF0);
		routing[1] = mapping.Load32(0x80);
		routing[2] = mapping.Load32(0xA0);
		routing[3] = mapping.Load32(0x300);
		routing[4] = mapping.Load32(0x320);
		routing[5] = mapping.Load32(0x350);
		routing[6] = mapping.Load32(0x360);
		return (Native.GetCR3() & physicalMask) == root &&
			(Native.GetCR4() & (1UL << 12)) == pagingMode && MatchesSecondaryMtrr(physical, pat, memoryType);
	}

	private static bool TryInspectMtrr(ulong physicalAddress, out byte memoryType)
	{
		memoryType = 0;
		if (physicalAddress < 0x100000UL || Native.CpuIdRBX(0, 0) != 0x756E6547UL ||
			Native.CpuIdRDX(0, 0) != 0x49656E69UL || Native.CpuIdRCX(0, 0) != 0x6C65746EUL ||
			(Native.CpuIdRDX(1, 0) & (1UL << 12)) == 0 || Native.CpuIdRAX(0x80000000, 0) < 0x80000008UL)
			return false;

		var physicalBits = (int)(Native.CpuIdRAX(0x80000008, 0) & 0xFF);
		if (physicalBits < 32 || physicalBits > 52 || physicalAddress >= (1UL << physicalBits))
			return false;
		var capability = MsrNativeMethods.ReadMsr(0xFE);
		var count = (uint)(capability & 0xFF);
		if (count > 32)
			return false;
		var defaultMsr = MsrNativeMethods.ReadMsr(0x2FF);
		if ((defaultMsr & (1UL << 11)) == 0)
			return true;

		var defaultType = (byte)defaultMsr;
		if (!MtrrVerifier.IsMemoryType(defaultType) || (defaultType == 1 && (capability & (1UL << 10)) == 0))
			return false;
		var matchedTypes = 0u;
		for (var index = 0u; index < count; index++)
		{
			var baseMsr = MsrNativeMethods.ReadMsr(0x200UL + index * 2UL);
			var maskMsr = MsrNativeMethods.ReadMsr(0x201UL + index * 2UL);
			if (!MtrrVerifier.TryMatchVariableRange(baseMsr, maskMsr, physicalBits, physicalAddress, out var matches, out var type) ||
				(type == 1 && (capability & (1UL << 10)) == 0))
				return false;
			if (matches)
				matchedTypes |= 1U << type;
		}
		return MtrrVerifier.TryResolveTypes(matchedTypes, defaultType, out memoryType);
	}

	public static bool TestDirectMapping()
	{
		var physical = Native.GetCR3() & 0x000FFFFFFFFFF000UL;
		var direct = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(physical));
		return physical != 0 && !direct.IsNull &&
			PageTable.TryGetPhysicalAddressFromVirtual(direct, out var actual) && actual.ToUInt64() == physical &&
			PageTable.TryGetUncachedDirectMapping(physical, 0, out var candidate) && candidate == direct &&
			!PageTable.TryGetUncachedDirectMapping(physical, ulong.MaxValue, out _) &&
			!PageTable.TryGetUncachedDirectMapping(physical + 1, 0, out _) &&
			!PageTable.TryGetPhysicalAddressFromVirtual(new Pointer(0x0100000000000000UL), out _) &&
			PageTable.TestLargePageSplitting() && PageTable.TestCacheAliasAudit();
	}

	public static bool TryAuditCacheAliases(out uint aliases, out uint conflicts)
	{
		aliases = 0;
		conflicts = 0;
		return TryInspectBootstrap(out var physicalAddress, out var pat) &&
			PageTable.TryAuditCacheAliases(physicalAddress, pat, out aliases, out conflicts);
	}

	public static bool TryAuditEffectiveUncachedAliases(out bool allUncached)
	{
		allUncached = false;
		if (!TryInspectBootstrap(out var physicalAddress, out var pat) ||
			!TryInspectMtrr(physicalAddress, out var memoryType) ||
			!PageTable.TryAuditCacheAliases(physicalAddress, pat, out var aliases, out var conflicts))
			return false;
		allUncached = MtrrVerifier.AreAliasesDefinitelyUncached(memoryType, pat, aliases, conflicts);
		return true;
	}

	public static bool TestBootstrapRegisters()
	{
		if (!PageTable.TryReadBootstrapApicRegisters(out var id, out var version, out var spurious))
			return false;
		Debug.WriteLineM1("I", "interrupt", "x64_apic.bsp", "id", id, "version", version);
		Debug.WriteLine("x64.LocalAPIC: BSP spurious register ", new Hex(spurious));
		Debug.WriteLineM1("D", "interrupt", "x64_apic.bsp.spurious", "value", spurious);
		return (id >> 24) == ((uint)(Native.CpuIdRBX(1, 0) >> 24) & 0xFF) &&
			(version & 0xFF) != 0 && (version & 0xFF) != 0xFF;
	}

	public static bool HasUncachedDirectMapping()
	{
		if (!TryInspectBootstrap(out var physicalAddress, out var pat) ||
			!PageTable.TryGetUncachedDirectMapping(physicalAddress, pat, out _))
		{
			Debug.WriteLineM1("E", "interrupt", "x64_apic.uncacheable_mapping_unavailable");
			return false;
		}
		return true;
	}
}

#pragma warning disable CA1060 // Compiler intrinsic, not an operating-system P/Invoke.
internal static class MsrNativeMethods
{
	[DllImport("Mosa.Compiler.x64.Intrinsic::RdMSR")]
	internal static extern ulong ReadMsr(ulong index);
}
#pragma warning restore CA1060
