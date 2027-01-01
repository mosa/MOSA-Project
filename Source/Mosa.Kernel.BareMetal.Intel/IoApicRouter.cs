// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.Intel;

public sealed class IoApicRouter
{
	private const byte ActiveLow = 1;
	private const byte LevelTriggered = 2;
	private const byte FirmwareOverride = 4;
	private const byte Timer = 8;
	private readonly IoApicController[] controllers;
	private readonly byte[] routeFlags;

	private IoApicRouter(IoApicController[] controllers, IoApicRoutingMap map, byte[] routeFlags)
	{
		this.controllers = controllers;
		this.routeFlags = routeFlags;
		Map = map;
	}

	public IoApicRoutingMap Map { get; }

	public static IoApicRoutingError TryCreate(IoApicController[] controllers, MADTInterruptOverride[] overrides, byte bootstrapApicId, out IoApicRouter router)
	{
		router = null;
		if (bootstrapApicId == byte.MaxValue)
			return IoApicRoutingError.InvalidDestination;

		var error = IoApicRoutingMap.TryCreate(controllers, overrides, out var map);
		if (error != IoApicRoutingError.None)
			return error;

		var allMasked = true;
		for (var index = 0; index < controllers.Length; index++)
			allMasked &= controllers[index].TryMaskAll();
		if (!allMasked)
			return IoApicRoutingError.MaskFailed;

		map.TryResolveIsa(0, out var timerGsi);
		var routeFlags = new byte[map.Count];
		for (var index = 0; index < map.Count; index++)
		{
			var gsi = map.GetGlobalInterrupt(index);
			var activeLow = gsi != timerGsi;
			var levelTriggered = activeLow;
			var hasOverride = false;
			for (var overrideIndex = 0; overrideIndex < overrides.Length; overrideIndex++)
			{
				if (overrides[overrideIndex].GlobalSystemInterrupt != gsi)
					continue;

				activeLow = overrides[overrideIndex].ActiveLow;
				levelTriggered = overrides[overrideIndex].LevelTriggered;
				hasOverride = true;
				break;
			}

			routeFlags[index] = (byte)((activeLow ? ActiveLow : 0) | (levelTriggered ? LevelTriggered : 0) |
				(hasOverride ? FirmwareOverride : 0) | (gsi == timerGsi ? Timer : 0));
			var controller = FindController(controllers, gsi);
			if (!controller.TryConfigureMasked(gsi, map.GetVector(index), bootstrapApicId, activeLow, levelTriggered))
			{
				for (var reset = 0; reset < controllers.Length; reset++)
					allMasked &= controllers[reset].TryMaskAll();
				return allMasked ? IoApicRoutingError.ProgrammingFailed : IoApicRoutingError.MaskFailed;
			}
		}

		var ownedControllers = new IoApicController[controllers.Length];
		for (var index = 0; index < controllers.Length; index++)
			ownedControllers[index] = controllers[index];

		router = new IoApicRouter(ownedControllers, map, routeFlags);
		return IoApicRoutingError.None;
	}

	public bool TryConfigureDevice(int routeIndex, bool activeLow, bool levelTriggered, bool firstHandler)
	{
		if (routeIndex < 0 || routeIndex >= routeFlags.Length)
			return false;

		var existing = routeFlags[routeIndex];
		if ((existing & Timer) != 0)
			return false;

		var flags = (byte)((activeLow ? ActiveLow : 0) | (levelTriggered ? LevelTriggered : 0));
		if ((existing & FirmwareOverride) != 0)
			flags = (byte)(existing & (ActiveLow | LevelTriggered));
		if (!firstHandler)
			return (existing & (ActiveLow | LevelTriggered)) == flags;

		var gsi = Map.GetGlobalInterrupt(routeIndex);
		var controller = FindController(controllers, gsi);
		if (!controller.TrySetElectricalMasked(gsi, (flags & ActiveLow) != 0, (flags & LevelTriggered) != 0))
			return false;

		routeFlags[routeIndex] = (byte)((existing & FirmwareOverride) | flags);
		return true;
	}

	[NoSafePoint]
	public bool TrySetMasked(uint gsi, bool masked)
	{
		var controller = FindController(controllers, gsi);
		return controller != null && controller.TrySetMasked(gsi, masked);
	}

	[NoSafePoint]
	public bool TryRetargetMasked(uint gsi, byte destinationApicId)
	{
		var controller = FindController(controllers, gsi);
		return controller != null && controller.TryRetargetMasked(gsi, destinationApicId);
	}

	[NoSafePoint]
	private static IoApicController FindController(IoApicController[] controllers, uint gsi)
	{
		for (var index = 0; index < controllers.Length; index++)
		{
			if (controllers[index].Contains(gsi))
				return controllers[index];
		}

		return null;
	}
}
