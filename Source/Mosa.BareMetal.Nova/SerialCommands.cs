// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova;

internal static class SerialCommands
{
	private const string RebootCommand = "MOSA.REBOOT";
	private const string ShutdownCommand = "MOSA.SHUTDOWN";

	internal static void Start()
	{
		var architecture = Platform.GetPlatformArchitecture();

		if (Debug.IsEnabled && architecture is PlatformArchitecture.X86 or PlatformArchitecture.X64)
			Scheduler.CreateThread(Run, "Serial commands", SchedulerPriority.Low);
	}

	private static void Run()
	{
		var position = 0;
		var reboot = true;
		var shutdown = true;

		for (;;)
		{
			// Read COM1's line-status register directly; never block waiting for a byte.
			if ((Platform.IO.In8(0x3FD) & 1) == 0)
			{
				Scheduler.IdleForStatistics();
				continue;
			}

			var value = Platform.IO.In8(0x3F8);
			if (value == '\r')
				continue;

			if (value == '\n')
			{
				if (reboot && position == RebootCommand.Length)
					Reboot();
				else if (shutdown && position == ShutdownCommand.Length)
					Shutdown();

				position = 0;
				reboot = shutdown = true;
			}
			else
			{
				reboot &= position < RebootCommand.Length && value == RebootCommand[position];
				shutdown &= position < ShutdownCommand.Length && value == ShutdownCommand[position];
				if (position <= ShutdownCommand.Length)
					position++;
			}
		}
	}

	private static void Shutdown()
	{
		Debug.WriteLineM1("I", "nova", "shutdown.accepted");
		if (!Platform.TryShutdown())
			Debug.WriteLineM1("E", "nova", "shutdown.failed");
	}

	private static void Reboot()
	{
		Debug.WriteLine("MOSA.REBOOT: accepted");
		Debug.WriteLineM1("I", "nova", "reboot.accepted");
		var pc = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<PCService>();

		if (pc != null && pc.Reset())
			return;

		Debug.WriteLine("MOSA.REBOOT: ACPI reset unavailable; requesting chipset reset.");
		Debug.WriteLineM1("W", "nova", "reboot.acpi_unavailable");
		Platform.IO.Out8(0xCF9, 0x02);
		Platform.IO.Out8(0xCF9, 0x06);
	}
}
