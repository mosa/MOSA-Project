// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.Intel;

public static class IoApicInterrupts
{
	private static IoApicRouter router;
	private static int active;

	private static IoApicRouter Current { [NoSafePoint] get => System.Threading.Interlocked.CompareExchange(ref active, 0, 0) != 0 ? router : null; }

	public static bool IsActive { [NoSafePoint] get => Current != null; }

	public static void Initialize(IoApicController[] controllers, MADTInterruptOverride[] overrides, byte bootstrapApicId)
	{
		var error = IoApicRouter.TryCreate(controllers, overrides, bootstrapApicId, out var prepared);
		if (error != IoApicRoutingError.None)
		{
			Debug.WriteLineM1("E", "interrupt", "ioapic.initialize_failed", "error", (ulong)error);
			Debug.Fatal();
		}

		var state = Platform.Interrupt.SaveAndDisable();
		try
		{
			if (!PIC.TryMaskAll(out var master, out var slave))
			{
				if (!PIC.TryRestoreMasks(master, slave))
					Debug.Fatal();

				Debug.WriteLineM1("E", "interrupt", "ioapic.pic_mask_failed");
				Debug.Fatal();
			}

			router = prepared;
			System.Threading.Interlocked.Exchange(ref active, 1);
			if (!prepared.Map.TryResolveIsa(0, out var timer) || !prepared.TrySetMasked(timer, false))
			{
				System.Threading.Interlocked.Exchange(ref active, 0);
				var timerMasked = prepared.TrySetMasked(timer, true);
				var picRestored = PIC.TryRestoreMasks(master, slave);
				if (!timerMasked || !picRestored)
					Debug.WriteLineM1("E", "interrupt", "ioapic.rollback_failed");

				Debug.WriteLineM1("E", "interrupt", "ioapic.timer_enable_failed");
				Debug.Fatal();
			}
		}
		finally
		{
			Platform.Interrupt.Restore(state);
		}

		Debug.WriteLineM1("I", "interrupt", "ioapic.routing_enabled", "routes", (ulong)prepared.Map.Count);
	}

	[NoSafePoint]
	public static int GetRouteForVector(uint vector)
	{
		var current = Current;
		return current == null ? -1 : current.Map.GetRouteIndexForVector(vector);
	}

	public static int Resolve(uint interrupt, bool isa)
	{
		var current = Current;
		return current == null ? interrupt < 32 ? (int)interrupt : -1 : current.Map.GetDeviceRouteIndex(interrupt, isa);
	}

	public static bool Configure(byte route, bool activeLow, bool levelTriggered, bool firstHandler)
	{
		var current = Current;
		return current == null || current.TryConfigureDevice(route, activeLow, levelTriggered, firstHandler);
	}

	public static void SetMasked(byte route, bool masked)
	{
		var current = Current;
		if (current == null)
		{
			if (masked)
				PIC.DisableIRQ(route);
			else
				PIC.EnableIRQ(route);
			return;
		}

		if (route >= current.Map.Count || !current.TrySetMasked(current.Map.GetGlobalInterrupt(route), masked))
		{
			Debug.WriteLineM1("E", "interrupt", "ioapic.mask_failed", "route", route);
			Debug.Fatal();
		}
	}

	public static int GetVector(uint gsi)
	{
		var current = Current;
		return current != null && current.Map.TryGetVector(gsi, out var vector) ? vector : -1;
	}

	public static bool TryMask(uint gsi, bool masked)
	{
		var current = Current;
		return current != null && current.Map.TryResolveIsa(0, out var timer) && gsi != timer && current.TrySetMasked(gsi, masked);
	}

	public static bool TryTarget(uint gsi, int processorSlot)
	{
		var current = Current;
		if (current == null || !Scheduler.IsProcessorStarted(processorSlot) || processorSlot >= ProcessorInformation.TopologySlotCount ||
			current.Map.GetRouteIndex(gsi) < 0 || !current.Map.TryResolveIsa(0, out var timer) || gsi == timer)
			return false;

		var apicId = ProcessorInformation.GetTopology(processorSlot).ApicId;
		return apicId < byte.MaxValue && current.TryRetargetMasked(gsi, (byte)apicId);
	}
}
