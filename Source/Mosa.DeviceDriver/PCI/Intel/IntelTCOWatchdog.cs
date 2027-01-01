// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.PCI;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.Intel;

/// <summary>
/// Opt-in iTCO watchdog support for Intel ICH10 LPC bridges.
/// </summary>
public sealed class IntelTCOWatchdog : BaseDeviceDriver, IWatchdogDevice
{
	private IntelTCOWatchdogController watchdog;

	public override void Initialize()
	{
		Device.Name = "IntelTCOWatchdog";

		if (Device.Configuration is not PCIDeviceConfiguration configuration ||
			configuration.VendorID != 0x8086 ||
			configuration.ClassCode != 0x06 ||
			configuration.SubClassCode != 0x01 ||
			!IntelTCOWatchdogResources.IsSupportedLPCDevice(configuration.DeviceID))
		{
			Device.Status = DeviceStatus.NotFound;
			return;
		}

		var controller = configuration.Controller;
		var pmBaseRegister = controller.ReadConfig32(configuration, (byte)IntelTCOWatchdogResources.PMBaseRegister);
		var acpiControl = controller.ReadConfig8(configuration, IntelTCOWatchdogResources.ACPIControlRegister);
		var rcbaRegister = controller.ReadConfig32(configuration, (byte)IntelTCOWatchdogResources.RCBARegister);

		if (!IntelTCOWatchdogResources.TryGetTCOBase(pmBaseRegister, acpiControl, out var tcoBase, out var smiEnablePort) ||
			!IntelTCOWatchdogResources.TryGetGCSPage(rcbaRegister, out var gcsPageBase, out var gcsOffset))
		{
			Device.Status = DeviceStatus.NotFound;
			return;
		}

		var gcsPage = HAL.GetPhysicalMemory(new Pointer(gcsPageBase), IntelTCOWatchdogResources.PageSize);
		if (gcsPage.Address.IsNull || gcsPage.Size < IntelTCOWatchdogResources.PageSize)
		{
			Device.Status = DeviceStatus.Error;
			return;
		}

		watchdog = new IntelTCOWatchdogController(new HardwareRegisterAccess(tcoBase, smiEnablePort, gcsPage, gcsOffset));
	}

	public override void Probe() => Device.Status = watchdog == null ? DeviceStatus.NotFound : DeviceStatus.Available;

	public override void Start()
	{
		// Registering the watchdog makes its explicit control API available; it never arms the reset timer.
		Device.Status = DeviceStatus.Online;
	}

	public bool StartWatchdog(uint timeoutSeconds) => watchdog != null && watchdog.Start(timeoutSeconds);

	public bool FeedWatchdog() => watchdog != null && watchdog.Feed();

	public bool StopWatchdog() => watchdog == null || watchdog.Stop();

	public override void Stop()
	{
		if (StopWatchdog())
			Device.Status = DeviceStatus.Offline;
	}

	private sealed class HardwareRegisterAccess : IIntelTCORegisterAccess
	{
		private readonly ushort tcoBase;
		private readonly ushort smiEnablePort;
		private readonly ConstrainedPointer gcsPage;
		private readonly uint gcsOffset;

		public HardwareRegisterAccess(ushort tcoBase, ushort smiEnablePort, ConstrainedPointer gcsPage, uint gcsOffset)
		{
			this.tcoBase = tcoBase;
			this.smiEnablePort = smiEnablePort;
			this.gcsPage = gcsPage;
			this.gcsOffset = gcsOffset;
		}

		public ushort Read16(uint offset) => HAL.In16((ushort)(tcoBase + offset));

		public void Write16(uint offset, ushort value) => HAL.Out16((ushort)(tcoBase + offset), value);

		public uint ReadSMIEnable() => HAL.In32(smiEnablePort);

		public uint ReadGCS() => gcsPage.Read32(gcsOffset);

		public void WriteGCS(uint value) => gcsPage.Write32(gcsOffset, value);
	}
}
