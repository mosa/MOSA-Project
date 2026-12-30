// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.Intel;

namespace Mosa.Kernel.BareMetal.x86;

internal static class IoApicBootstrap
{
	internal static void Initialize()
	{
		var inventory = AcpiProcessorDiscovery.Inventory;
		if (MicrovmInterruptController.IsSupportedProfile || inventory == null || inventory.IoApics.Length == 0)
			return;

		if (!LocalAPIC.IsInitialized || !ProcessorTopology.HasBootstrapApicId || ProcessorTopology.BootstrapApicId >= byte.MaxValue)
		{
			Debug.WriteLineM1("E", "interrupt", "x86_ioapic.local_apic_unavailable");
			Debug.Fatal();
		}

		var controllers = new IoApicController[inventory.IoApics.Length];
		for (var index = 0; index < controllers.Length; index++)
		{
			if (!PageTable.TryGetVerifiedIoApicMapping(index, out var mapping))
			{
				Debug.WriteLineM1("E", "interrupt", "x86_ioapic.mapping_unavailable", "index", (ulong)index);
				Debug.Fatal();
			}

			controllers[index] = new IoApicController(new IoApicMmioRegisters(mapping), inventory.IoApics[index].GlobalSystemInterruptBase);
		}

		IoApicInterrupts.Initialize(controllers, inventory.InterruptOverrides, (byte)ProcessorTopology.BootstrapApicId);
	}
}
