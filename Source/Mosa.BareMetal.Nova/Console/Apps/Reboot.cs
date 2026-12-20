// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class Reboot : IApp
{
	public string Name => "Reboot";

	public string Description => "Reboots the computer.";

	public void Execute()
	{
		var pc = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<PCService>();
		if (pc == null)
		{
			System.Console.WriteLine("Reboot is not supported on this platform.");
			return;
		}

		System.Console.WriteLine("Rebooting...");
		var success = pc.Reset();

		if (!success) System.Console.WriteLine("Error while trying to reboot.");

		for (; ; ) HAL.Yield();
	}
}
