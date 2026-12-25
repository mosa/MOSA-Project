// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class Shutdown : IApp
{
	public string Name => "Shutdown";

	public string Description => "Shuts down the computer.";

	public void Execute()
	{
		System.Console.WriteLine("Shutting down...");
		if (!Kernel.BareMetal.Platform.TryShutdown())
		{
			System.Console.WriteLine("Shutdown failed or is not supported on this platform.");
			return;
		}

		for (; ; ) HAL.Yield();
	}
}
