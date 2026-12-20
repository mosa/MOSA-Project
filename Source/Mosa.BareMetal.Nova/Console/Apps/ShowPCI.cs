// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.PCI;

namespace Mosa.BareMetal.Nova.Console.Apps;

public class ShowPCI : IApp
{
	public string Name => "ShowPCI";

	public string Description => "Shows information about PCI devices.";

	public void Execute() => Execute(new ReportOutput());

	public void Execute(ReportOutput output)
	{
		output.Write("> Probing for PCI devices...");
		var devices = ConsoleMode.DeviceService.GetAllDevices(DeviceBusType.PCI);
		output.WriteLine("[Completed: " + devices.Count + " found]");

		foreach (var device in devices)
		{
			output.Write("  ");
			output.Bullet(ConsoleColor.Yellow);
			output.Write(" ");

			var pciDevice = (PCIDeviceConfiguration)device.Configuration;
			var name = device.DeviceDriverRegistryEntry == null ? "UnknownPCIDevice" : device.Name;

			output.InBrackets(pciDevice.Name + ": " + name + " " + pciDevice.VendorID.ToString("x") + ":" + pciDevice.DeviceID.ToString("x") + " " + pciDevice.SubSystemID.ToString("x") + ":" + pciDevice.SubSystemVendorID.ToString("x") + " (" + pciDevice.ClassCode.ToString("x") + ":" + pciDevice.SubClassCode.ToString("x") + ":" + pciDevice.ProgIF.ToString("x") + ":" + pciDevice.RevisionID.ToString("x") + ")", ConsoleColor.White, ConsoleColor.Green);
			output.WriteLine();
		}
	}
}
