// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.Intel;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x64;

internal static class IoApicBootstrap
{
	internal static Pointer LocalApicMapping { [NoSafePoint] get; private set; }

	internal static void Initialize()
	{
		var inventory = AcpiProcessorDiscovery.Inventory;
		if (inventory == null || inventory.IoApics.Length == 0)
			return;

		var localApic = PageTable.BootstrapIoApicLocalApicMapping;
		if (localApic.IsNull || !LocalAPIC.ActivateSpuriousInterrupt(localApic))
		{
			Debug.WriteLineM1("E", "interrupt", "x64_ioapic.local_apic_unavailable");
			Debug.Fatal();
		}

		var apicId = localApic.Load32(0x20) >> 24;
		if (apicId >= byte.MaxValue)
		{
			Debug.WriteLineM1("E", "interrupt", "x64_ioapic.bsp_id_invalid");
			Debug.Fatal();
		}

		var controllers = new IoApicController[inventory.IoApics.Length];
		for (var index = 0; index < controllers.Length; index++)
		{
			if (!PageTable.TryGetVerifiedIoApicMapping(index, out var mapping))
			{
				Debug.WriteLineM1("E", "interrupt", "x64_ioapic.mapping_unavailable", "index", (ulong)index);
				Debug.Fatal();
			}

			controllers[index] = new IoApicController(new IoApicMmioRegisters(mapping), inventory.IoApics[index].GlobalSystemInterruptBase);
		}

		LocalApicMapping = localApic;
		IoApicInterrupts.Initialize(controllers, inventory.InterruptOverrides, (byte)apicId);
	}
}
