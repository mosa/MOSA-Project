// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

internal static class AcpiShutdown
{
	internal static bool TryShutdown()
	{
		if (!AcpiProcessorDiscovery.TryFindTable(0x50434146, out var fadt) || fadt.Length < 116 ||
			!AcpiShutdownTables.TryGetControlPort(fadt, 64, 172, out var portA) || portA == 0 ||
			!AcpiShutdownTables.TryGetControlPort(fadt, 68, 184, out var portB) || fadt[89] < 2 ||
			(AcpiShutdownTables.Read32(fadt, 112) & (1u << 20)) != 0)
		{
			Debug.WriteLineM1("E", "power", "shutdown.control_unavailable");
			return false;
		}

		var dsdtAddress = (ulong)AcpiShutdownTables.Read32(fadt, 40);
		if (fadt.Length >= 148 && AcpiShutdownTables.Read64(fadt, 140) != 0)
			dsdtAddress = AcpiShutdownTables.Read64(fadt, 140);

		if (!AcpiProcessorDiscovery.TryReadTable(dsdtAddress, 0x54445344, out var dsdt) ||
			!AcpiShutdownTables.TryGetSleepTypes(dsdt, out var typeA, out var typeB))
		{
			Debug.WriteLineM1("E", "power", "shutdown.s5_unavailable");
			return false;
		}

		if ((Native.In16(portA) & 1) == 0)
		{
			var smiPort = AcpiShutdownTables.Read32(fadt, 48);
			if (smiPort == 0 || smiPort > ushort.MaxValue || fadt[52] == 0)
			{
				Debug.WriteLineM1("E", "power", "shutdown.acpi_enable_unavailable");
				return false;
			}

			Native.Out8((ushort)smiPort, fadt[52]);
			for (var attempt = 0; attempt < 300 && (Native.In16(portA) & 1) == 0; attempt++)
				HAL.Sleep(10);

			if ((Native.In16(portA) & 1) == 0)
			{
				Debug.WriteLineM1("E", "power", "shutdown.acpi_enable_failed");
				return false;
			}
		}

		var devices = Kernel.ServiceManager.GetFirstService<DeviceService>();
		if (devices != null)
		{
			foreach (var device in devices.GetDevices<IWatchdogDevice>(DeviceStatus.Online))
			{
				if (device.DeviceDriver is IWatchdogDevice watchdog && !watchdog.StopWatchdog())
				{
					Debug.WriteLineM1("E", "power", "shutdown.watchdog_stop_failed");
					return false;
				}
			}
		}

		Debug.WriteLineM1("I", "power", "shutdown.s5_requested", "port", portA);
		Native.Out16(portA, (ushort)((Native.In16(portA) & ~0x3C00) | typeA | 0x2000));
		if (portB != 0)
			Native.Out16(portB, (ushort)((Native.In16(portB) & ~0x3C00) | typeB | 0x2000));

		HAL.Sleep(3000);
		Debug.WriteLineM1("E", "power", "shutdown.s5_not_completed");
		return false;
	}
}
