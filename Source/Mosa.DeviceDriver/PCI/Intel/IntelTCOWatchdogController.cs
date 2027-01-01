// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.Intel;

internal interface IIntelTCORegisterAccess
{
	ushort Read16(uint offset);

	void Write16(uint offset, ushort value);

	uint ReadSMIEnable();

	uint ReadGCS();

	void WriteGCS(uint value);
}

internal static class IntelTCOWatchdogResources
{
	public const uint PMBaseRegister = 0x40;
	public const byte ACPIControlRegister = 0x44;
	public const uint RCBARegister = 0xF0;
	public const uint TCOOffset = 0x60;
	public const uint SMIEnableOffset = 0x30;
	public const uint GCSOffset = 0x3410;
	public const uint PMBaseAddressMask = 0x0000FF80;
	public const uint ACPIEnableMask = 0x80;
	public const uint SMITCOEnableMask = 0x2000;
	public const uint RCBAEnable = 0x01;
	public const uint RCBAAddressMask = 0xFFFFC000;
	public const uint PageSize = 0x1000;

	public static bool IsSupportedLPCDevice(ushort deviceId) => deviceId is 0x3A14 or 0x3A16 or 0x3A18 or 0x3A1A;

	public static bool TryGetTCOBase(uint pmBaseRegister, byte acpiControl, out ushort tcoBase, out ushort smiEnablePort)
	{
		tcoBase = 0;
		smiEnablePort = 0;

		if (pmBaseRegister == uint.MaxValue || acpiControl == byte.MaxValue || (acpiControl & ACPIEnableMask) == 0)
			return false;

		var pmBase = pmBaseRegister & PMBaseAddressMask;
		var tcoAddress = (ulong)pmBase + TCOOffset;
		var smiAddress = (ulong)pmBase + SMIEnableOffset;
		if (pmBase < 0x0400 || tcoAddress > ushort.MaxValue - 0x12 || smiAddress > ushort.MaxValue - sizeof(uint) + 1)
			return false;

		tcoBase = (ushort)tcoAddress;
		smiEnablePort = (ushort)smiAddress;
		return true;
	}

	public static bool IsSMITCOEnabled(uint smiEnable) => (smiEnable & SMITCOEnableMask) != 0;

	public static bool TryGetGCSPage(uint register, out uint pageBase, out uint offset)
	{
		pageBase = 0;
		offset = 0;

		if (register == uint.MaxValue || (register & RCBAEnable) == 0)
			return false;

		var rcbaBase = register & RCBAAddressMask;
		if (rcbaBase == 0 || rcbaBase > uint.MaxValue - GCSOffset)
			return false;

		var address = (ulong)rcbaBase + GCSOffset;
		pageBase = (uint)(address & ~(PageSize - 1));
		offset = (uint)(address & (PageSize - 1));
		return pageBase != 0 && offset <= PageSize - sizeof(uint);
	}
}

internal sealed class IntelTCOWatchdogController
{
	private const uint ReloadOffset = 0x00;
	private const uint Status1Offset = 0x04;
	private const uint Status2Offset = 0x06;
	private const uint Control1Offset = 0x08;
	private const uint TimerOffset = 0x12;
	private const ushort TimeoutStatus = 0x0008;
	private const ushort SecondTimeoutStatus = 0x0002;
	// NMI_NOW is write-one-to-toggle, so mask it out when writing TCO1_CNT.
	private const ushort NmiNowMask = 0x0100;
	private const ushort HaltMask = 0x0800;
	private const ushort LockMask = 0x1000;
	private const ushort TimerValueMask = 0x03FF;
	private const uint NoRebootMask = 0x20;
	private const uint MinimumTimeoutSeconds = 3;
	private const uint MaximumTimeoutSeconds = 614;

	private readonly IIntelTCORegisterAccess registers;
	private readonly object sync = new object();
	private bool restoreNoReboot;

	public bool IsArmed { get; private set; }

	public IntelTCOWatchdogController(IIntelTCORegisterAccess registers) => this.registers = registers;

	public bool Start(uint timeoutSeconds)
	{
		lock (sync)
		{
			if (IsArmed || restoreNoReboot || timeoutSeconds < MinimumTimeoutSeconds || timeoutSeconds > MaximumTimeoutSeconds)
				return false;

			var control = registers.Read16(Control1Offset);
			if ((control & LockMask) != 0 || (control & HaltMask) == 0)
				return false;

			var ticks = (ushort)(timeoutSeconds * 10 / 6);
			if (ticks < 4 || ticks > TimerValueMask)
				return false;

			// Keep firmware-owned SMI routing untouched; TCO_EN can dispatch a handler that clears the timeout.
			if (IntelTCOWatchdogResources.IsSMITCOEnabled(registers.ReadSMIEnable()))
				return false;

			registers.Write16(Status1Offset, TimeoutStatus);
			registers.Write16(Status2Offset, SecondTimeoutStatus);
			if ((registers.Read16(Status1Offset) & TimeoutStatus) != 0 || (registers.Read16(Status2Offset) & SecondTimeoutStatus) != 0)
				return false;

			var timer = registers.Read16(TimerOffset);
			registers.Write16(TimerOffset, (ushort)((timer & ~TimerValueMask) | ticks));
			if ((registers.Read16(TimerOffset) & TimerValueMask) != ticks)
				return false;

			registers.Write16(ReloadOffset, 1);

			var gcs = registers.ReadGCS();
			if ((gcs & NoRebootMask) != 0)
			{
				restoreNoReboot = true;
				registers.WriteGCS(gcs & ~NoRebootMask);
				if ((registers.ReadGCS() & NoRebootMask) != 0)
				{
					RestoreNoReboot();
					return false;
				}
			}

			control = registers.Read16(Control1Offset);
			if ((control & LockMask) != 0 || IntelTCOWatchdogResources.IsSMITCOEnabled(registers.ReadSMIEnable()))
			{
				RestoreNoReboot();
				return false;
			}

			registers.Write16(Control1Offset, (ushort)(control & ~NmiNowMask & ~HaltMask));
			if ((registers.Read16(Control1Offset) & ~NmiNowMask & HaltMask) != 0)
			{
				RestoreNoReboot();
				return false;
			}

			IsArmed = true;
			return true;
		}
	}

	public bool Feed()
	{
		lock (sync)
		{
			if (!IsArmed)
				return false;

			if ((registers.Read16(Control1Offset) & HaltMask) != 0)
				return false;

			registers.Write16(ReloadOffset, 1);
			return true;
		}
	}

	public bool Stop()
	{
		lock (sync)
		{
			if (IsArmed)
			{
				var control = registers.Read16(Control1Offset);
				if ((control & LockMask) != 0)
					return false;

				if ((control & HaltMask) == 0)
				{
					registers.Write16(Control1Offset, (ushort)(control & ~NmiNowMask | HaltMask));
					if ((registers.Read16(Control1Offset) & ~NmiNowMask & HaltMask) == 0)
						return false;
				}

				IsArmed = false;
			}
			else if ((registers.Read16(Control1Offset) & HaltMask) == 0)
			{
				return false;
			}

			return RestoreNoReboot();
		}
	}

	private bool RestoreNoReboot()
	{
		if (!restoreNoReboot)
			return true;

		var gcs = registers.ReadGCS();
		registers.WriteGCS(gcs | NoRebootMask);
		if ((registers.ReadGCS() & NoRebootMask) == 0)
			return false;

		restoreNoReboot = false;
		return true;
	}
}
