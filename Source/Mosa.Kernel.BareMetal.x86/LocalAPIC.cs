// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

public static class LocalAPIC
{
	public const uint IA32_APIC_BASE_MSR = 0x1B;
	public const uint IA32_APIC_BASE_MSR_X2APIC = 1 << 10;
	public const uint IA32_APIC_BASE_MSR_ENABLE = 0x800;

	public const uint SpuriousVector = 0xFF;
	public const uint EOI = 0xB0;
	public const uint ICR_LOW = 0x300;
	public const uint ICR_HIGH = 0x310;
	public const uint ICR_DELIVERY_PENDING = 1 << 12;
	public const uint IPI_DELIVERY_MODE_INIT = 5 << 8;
	public const uint IPI_DELIVERY_MODE_STARTUP = 6 << 8;
	public const uint IPI_LEVEL_ASSERT = 1 << 14;
	public const uint IPI_TRIGGER_LEVEL = 1 << 15;

	private const uint IpiDeliveryWaitLimit = 100000;

	public const uint CPUID_FEAT_EDX_APIC = 1 << 9;

	public static Pointer Pointer;

	public static bool IsInitialized;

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

	public static void Setup(Pointer ptr)
	{
		if (ptr.IsNull || !CheckAPIC() || !MSR.HasMSR())
			return;

		var apicBase = MSR.GetMSR(IA32_APIC_BASE_MSR);
		if (((uint)apicBase & IA32_APIC_BASE_MSR_X2APIC) != 0)
			return;

		Pointer = ptr;

		// Hardware enable the Local APIC if it wasn't enabled
		SetAPICBase(GetAPICBase());

		// Enable the local APIC and select a valid spurious interrupt vector.
		WriteRegister(0xF0, (ReadRegister(0xF0) & 0xFFFFFF00) | 0x1FF);

		IsInitialized = true;
	}

	public static void SetAPICBase(Pointer apic)
	{
		var current = MSR.GetMSR(IA32_APIC_BASE_MSR);
		var eax = (uint)current;
		var edx = (uint)(current >> 32);

		eax = (eax & 0xFFF) | ((uint)apic & 0xFFFFF000) | IA32_APIC_BASE_MSR_ENABLE;

		MSR.SetMSR(IA32_APIC_BASE_MSR, eax, edx);
	}

	public static Pointer GetAPICBase()
	{
		var msr = MSR.GetMSR(IA32_APIC_BASE_MSR);
		return (Pointer)((uint)msr & 0xFFFFF000);
	}

	public static byte GetLocalApicId() => (byte)(ReadRegister(0x20) >> 24);

	public static bool TrySendIpi(byte destinationApicId, uint command)
	{
		if (!IsInitialized || !WaitForIpiDelivery())
			return false;

		WriteRegister(ICR_HIGH, (uint)destinationApicId << 24);
		WriteRegister(ICR_LOW, command);

		return WaitForIpiDelivery();
	}

	private static bool WaitForIpiDelivery()
	{
		for (var attempt = 0u; attempt < IpiDeliveryWaitLimit; attempt++)
		{
			if ((ReadRegister(ICR_LOW) & ICR_DELIVERY_PENDING) == 0)
				return true;

			Native.Pause();
		}

		return false;
	}

	public static bool CheckAPIC()
	{
		var eax = Native.CpuIdEAX(1, 0);
		var edx = Native.CpuIdEDX(1, 0);

		return (edx & CPUID_FEAT_EDX_APIC) != 0;
	}

	public static uint ReadRegister(uint reg)
	{
		return Pointer.Load32(reg);
	}

	public static void WriteRegister(uint reg, uint value)
	{
		Pointer.Store32(reg, value);
	}

	public static void SendEndOfInterrupt()
	{
		if (!IsInitialized)
		{
			Debug.WriteLine("x86.LocalAPIC: cannot acknowledge interrupt before initialization");
			Debug.Fatal();
		}

		WriteRegister(EOI, 0);
	}
}
