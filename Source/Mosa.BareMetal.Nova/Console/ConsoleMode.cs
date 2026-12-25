// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.Console;

public static class ConsoleMode
{
	public static DeviceService DeviceService => Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>()
		?? throw new InvalidOperationException("Nova device service is unavailable.");

	public static void Initialize()
	{
		Debug.WriteLineM1("I", "console", "initialized", "mode", "text");

		System.Console.BackgroundColor = ConsoleColor.Black;
		System.Console.ForegroundColor = ConsoleColor.White;
		System.Console.Clear();

		AppManager.Execute("ShowISA");
		AppManager.Execute("ShowPCI");
		AppManager.Execute("ShowDisks");
		AppManager.Execute("ShowCPU");
		AppManager.Execute("ShowFS");
		AppManager.Execute("Shell");

		System.Console.WriteLine("User has decided to exit out of shell.");

		var pcService = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<PCService>();
		if (pcService == null)
		{
			System.Console.WriteLine("Shutdown is not supported on this platform.");
		}
		else
		{
			System.Console.WriteLine("Shutting down...");
			var success = pcService.Shutdown();

			if (!success) System.Console.WriteLine("Error while trying to shut down.");
		}

		for (; ; ) HAL.Yield();
	}

	public static void InBrackets(string message, ConsoleColor outerColor, ConsoleColor innerColor)
	{
		var restore = System.Console.ForegroundColor;
		System.Console.ForegroundColor = outerColor;
		System.Console.Write("[");
		System.Console.ForegroundColor = innerColor;
		System.Console.Write(message);
		System.Console.ForegroundColor = outerColor;
		System.Console.Write("]");
		System.Console.ForegroundColor = restore;
	}

	public static void Bullet(ConsoleColor color)
	{
		var restore = System.Console.ForegroundColor;
		System.Console.ForegroundColor = color;
		System.Console.Write("*");
		System.Console.ForegroundColor = restore;
	}
}
