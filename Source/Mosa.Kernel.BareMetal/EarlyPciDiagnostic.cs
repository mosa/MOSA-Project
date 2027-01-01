// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal;

internal static class EarlyPciDiagnostic
{
	private const ushort ConfigAddress = 0xCF8;
	private const ushort ConfigData = 0xCFC;
	private const int DevicesPerPage = 16;

	public static void Run()
	{
		ScreenConsole.ClearScreen();
		ScreenConsole.WriteLine("Early PCI inventory (hex): bus:slot.function vendor:device class");
		var lines = 0;
		var total = 0;

		for (var bus = 0u; bus < 256; bus++)
		{
			for (var slot = 0u; slot < 32; slot++)
			{
				var id = ReadConfig(bus, slot, 0, 0);
				if ((id & 0xFFFF) == 0xFFFF)
					continue;

				var header = ReadConfig(bus, slot, 0, 0x0C);
				var functions = (header & 0x00800000) != 0 ? 8u : 1u;
				for (var function = 0u; function < functions; function++)
				{
					id = function == 0 ? id : ReadConfig(bus, slot, function, 0);
					if ((id & 0xFFFF) == 0xFFFF)
						continue;

					if (lines == DevicesPerPage)
					{
						WaitForSpace("More devices: press SPACE to continue.");
						ScreenConsole.ClearScreen();
						ScreenConsole.WriteLine("Early PCI inventory (continued)");
						lines = 0;
					}

					var classification = ReadConfig(bus, slot, function, 8);
					ScreenConsole.WriteValueAsHex(bus, 2);
					ScreenConsole.Write(":");
					ScreenConsole.WriteValueAsHex(slot, 2);
					ScreenConsole.Write(".");
					ScreenConsole.WriteValueAsHex(function, 1);
					ScreenConsole.Write(" ");
					ScreenConsole.WriteValueAsHex(id & 0xFFFF, 4);
					ScreenConsole.Write(":");
					ScreenConsole.WriteValueAsHex(id >> 16, 4);
					ScreenConsole.Write(" ");
					ScreenConsole.WriteValueAsHex(classification >> 8, 6);
					ScreenConsole.WriteLine();
					lines++;
					total++;
				}
			}
		}

		ScreenConsole.Write("PCI functions found: ");
		ScreenConsole.WriteValue((ulong)total);
		ScreenConsole.WriteLine();
		WaitForSpace("Inventory complete. Press SPACE to continue boot.");
		ScreenConsole.ClearScreen();
	}

	private static uint ReadConfig(uint bus, uint slot, uint function, uint offset)
	{
		Platform.IO.Out32(ConfigAddress, 0x80000000u | (bus << 16) | (slot << 11) | (function << 8) | offset);
		return Platform.IO.In32(ConfigData);
	}

	private static void WaitForSpace(string message)
	{
		ScreenConsole.WriteLine(message);
		while (true)
		{
			if ((Platform.IO.In8(0x64) & 1) != 0 && Platform.IO.In8(0x60) == 0x39)
				return;
		}
	}
}
