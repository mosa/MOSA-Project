// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// Minimal one-vCPU QEMU microvm interrupt routing for the PIT's GSI2 override.
/// </summary>
[NoSafePoint]
internal static class MicrovmInterruptController
{
	private const uint IoApicAddress = 0xFEC00000;
	private const uint RegisterSelect = 0x00;
	private const uint RegisterWindow = 0x10;
	private const uint VersionRegister = 0x01;
	private const uint RedirectionTableBase = 0x10;
	private const uint TimerGsi = 2;
	private const uint TimerVector = 0x20;
	private const uint EntryMasked = 1u << 16;
	private const uint EntryTriggerMode = 1u << 15;
	private const uint EntryRemoteIrr = 1u << 14;
	private const uint EntryPolarity = 1u << 13;
	private const uint EntryDeliveryStatus = 1u << 12;
	private const uint EntryDestinationMode = 1u << 11;
	private const uint EntryDeliveryMode = 7u << 8;
	private const uint EntryVector = 0xFFu;
	private const uint WritableLowBits = EntryMasked | EntryTriggerMode | EntryPolarity | EntryDestinationMode | EntryDeliveryMode | EntryVector;

	private static Pointer registers;
	private static bool initialized;
	private static bool prepared;
	private static int capability = -1;
	private static uint savedLow;
	private static uint savedHigh;
	private static uint destinationApicId;
	private static bool entrySaved;
	private static byte savedPicMask;
	private static bool picMaskSaved;

	internal static bool IsInitialized => initialized;

	internal static bool IsSupportedProfile
	{
		get
		{
			if (capability >= 0)
				return capability != 0;
			var supported = Multiboot.Protocol == BootProtocol.Pvh && !BootSettings.EnableSecondaryProcessors &&
				BootOptions.IsValue("microvm-legacy-timer", "1") && Multiboot.Pvh.Rsdp.IsNull &&
				!FirmwarePerformanceTimer.IsAvailable && Platform.IsQemuMicrovmLegacyTimerProfile();
			Interlocked.CompareExchange(ref capability, supported ? 1 : 0, -1);
			return supported;
		}
	}

	internal static bool TryPrepare(Pointer mapping, uint apicId)
	{
		initialized = false;
		prepared = false;
		entrySaved = false;
		registers = Pointer.Zero;
		if (!IsSupportedProfile || mapping.IsNull || mapping.ToUInt32() != IoApicAddress || apicId > byte.MaxValue)
			return false;

		registers = mapping;
		var state = InterruptState.SaveAndDisable();
		try
		{
			registers.Store32(RegisterSelect, VersionRegister);
			var version = registers.Load32(RegisterWindow);
			if ((version & 0xFFu) != 0x20 || ((version >> 16) & 0xFFu) < TimerGsi)
			{
				registers = Pointer.Zero;
				entrySaved = false;
				return false;
			}

			destinationApicId = apicId;
			ReadEntry(TimerGsi, out savedLow, out savedHigh);
			entrySaved = true;
			WriteEntry(TimerGsi, savedLow | EntryMasked, savedHigh);
			ReadEntry(TimerGsi, out var maskedLow, out var maskedHigh);
			if ((maskedLow & EntryMasked) == 0 || maskedHigh != savedHigh)
			{
				WriteEntry(TimerGsi, savedLow, savedHigh);
				registers = Pointer.Zero;
				entrySaved = false;
				return false;
			}
			prepared = true;
			return true;
		}
		catch
		{
			if (entrySaved)
				WriteEntry(TimerGsi, savedLow, savedHigh);
			registers = Pointer.Zero;
			prepared = false;
			entrySaved = false;
			return false;
		}
		finally
		{
			InterruptState.Restore(state);
		}
	}

	// Caller must hold interrupts disabled until the PIT handler is published.
	internal static bool TryActivate()
	{
		if (!prepared || registers.IsNull)
			return false;
		try
		{
			savedPicMask = PIC.MaskIrq0();
			picMaskSaved = true;
			// Fixed, edge-triggered, active-high, physical destination, vector 0x20.
			var low = TimerVector;
			var high = destinationApicId << 24;
			WriteEntry(TimerGsi, low, high);
			ReadEntry(TimerGsi, out var actualLow, out var actualHigh);
			if ((actualLow & WritableLowBits) != low || actualHigh != high)
			{
				WriteEntry(TimerGsi, savedLow, savedHigh);
				RestorePicMask();
				registers = Pointer.Zero;
				prepared = false;
				entrySaved = false;
				return false;
			}

			initialized = true;
			Debug.WriteLineM1("I", "interrupt", "microvm.ioapic_timer_ready", "gsi", TimerGsi, "vector", TimerVector);
			return true;
		}
		catch
		{
			initialized = false;
			WriteEntry(TimerGsi, savedLow, savedHigh);
			RestorePicMask();
			registers = Pointer.Zero;
			prepared = false;
			entrySaved = false;
			return false;
		}
	}

	internal static void Reset()
	{
		initialized = false;
		if (entrySaved && !registers.IsNull)
			WriteEntry(TimerGsi, savedLow, savedHigh);
		RestorePicMask();
		registers = Pointer.Zero;
		prepared = false;
		entrySaved = false;
	}

	private static void RestorePicMask()
	{
		if (picMaskSaved)
			PIC.RestoreIrq0Mask(savedPicMask);
		picMaskSaved = false;
	}

	private static void ReadEntry(uint gsi, out uint low, out uint high)
	{
		registers.Store32(RegisterSelect, RedirectionTableBase + gsi * 2);
		low = registers.Load32(RegisterWindow);
		registers.Store32(RegisterSelect, RedirectionTableBase + gsi * 2 + 1);
		high = registers.Load32(RegisterWindow);
	}

	private static void WriteEntry(uint gsi, uint low, uint high)
	{
		registers.Store32(RegisterSelect, RedirectionTableBase + gsi * 2 + 1);
		registers.Store32(RegisterWindow, high);
		registers.Store32(RegisterSelect, RedirectionTableBase + gsi * 2);
		registers.Store32(RegisterWindow, low);
	}
}
