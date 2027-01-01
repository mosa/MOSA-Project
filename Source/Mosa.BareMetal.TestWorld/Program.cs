// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.TestWorld;

public static class Program
{
	public static void EntryPoint()
	{
		Debug.WriteLineM1("I", "testworld", "entrypoint.begin");

		Console.SetCursorPosition(0, 8);

		Console.WriteLine("Main loop started...");
		Debug.WriteLine("##PASS##");

		while (true)
		{
			HAL.Yield();
		}
	}
}
