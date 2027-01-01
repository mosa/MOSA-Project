// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.Intel;

public enum IoApicRoutingError
{
	None,
	NoControllers,
	InvalidController,
	OverlappingRanges,
	TooManyRedirections,
	InvalidOverride,
	MissingOverrideTarget,
	MissingTimer,
	InvalidDestination,
	MaskFailed,
	ProgrammingFailed
}

public sealed class IoApicRoutingMap
{
	private const int FirstDeviceVector = 32;
	private const int LastDeviceVector = 244;
	private const int IsaInterruptCount = 16;
	private readonly uint[] globalInterrupts;
	private readonly byte[] vectors;
	private readonly int[] vectorIndices;
	private readonly uint[] isaInterrupts;

	private IoApicRoutingMap(uint[] globalInterrupts, byte[] vectors, int[] vectorIndices, uint[] isaInterrupts)
	{
		this.globalInterrupts = globalInterrupts;
		this.vectors = vectors;
		this.vectorIndices = vectorIndices;
		this.isaInterrupts = isaInterrupts;
	}

	public int Count => globalInterrupts.Length;

	public uint GetGlobalInterrupt(int index) => globalInterrupts[index];

	public byte GetVector(int index) => vectors[index];

	[NoSafePoint]
	public int GetRouteIndexForVector(uint vector)
		=> vector < vectorIndices.Length ? vectorIndices[vector] - 1 : -1;

	[NoSafePoint]
	public int GetRouteIndex(uint globalInterrupt)
	{
		for (var index = 0; index < globalInterrupts.Length; index++)
			if (globalInterrupts[index] == globalInterrupt)
				return index;

		return -1;
	}

	[NoSafePoint]
	public int GetDeviceRouteIndex(uint interrupt, bool isa)
	{
		if (isa && (interrupt >= IsaInterruptCount || !TryResolveIsa((byte)interrupt, out interrupt)))
			return -1;

		return GetRouteIndex(interrupt);
	}

	[NoSafePoint]
	public bool TryGetGlobalInterrupt(uint vector, out uint globalInterrupt)
	{
		globalInterrupt = 0;
		var index = GetRouteIndexForVector(vector);
		if (index < 0)
			return false;

		globalInterrupt = globalInterrupts[index];
		return true;
	}

	[NoSafePoint]
	public bool TryGetVector(uint globalInterrupt, out byte vector)
	{
		var index = GetRouteIndex(globalInterrupt);
		if (index >= 0)
		{
			vector = vectors[index];
			return true;
		}

		vector = 0;
		return false;
	}

	[NoSafePoint]
	public bool TryResolveIsa(byte source, out uint globalInterrupt)
	{
		globalInterrupt = 0;
		if (source >= isaInterrupts.Length)
			return false;

		var candidate = isaInterrupts[source];
		if (!TryGetVector(candidate, out _))
			return false;

		globalInterrupt = candidate;
		return true;
	}

	public static IoApicRoutingError TryCreate(IoApicController[] controllers, MADTInterruptOverride[] overrides, out IoApicRoutingMap map)
	{
		map = null;
		if (controllers == null || controllers.Length == 0)
			return IoApicRoutingError.NoControllers;
		if (overrides == null)
			return IoApicRoutingError.InvalidOverride;

		var count = 0u;
		for (var index = 0; index < controllers.Length; index++)
		{
			var controller = controllers[index];
			if (controller == null)
				return IoApicRoutingError.InvalidController;

			for (var previous = 0; previous < index; previous++)
			{
				var other = controllers[previous];
				if (controller.Contains(other.GlobalSystemInterruptBase) || other.Contains(controller.GlobalSystemInterruptBase))
					return IoApicRoutingError.OverlappingRanges;
			}

			count += controller.RedirectionCount;
			if (count > LastDeviceVector - FirstDeviceVector + 1)
				return IoApicRoutingError.TooManyRedirections;
		}

		var isaInterrupts = new uint[IsaInterruptCount];
		var assignedSources = new bool[IsaInterruptCount];
		for (var source = 0; source < isaInterrupts.Length; source++)
			isaInterrupts[source] = (uint)source;

		for (var index = 0; index < overrides.Length; index++)
		{
			var entry = overrides[index];
			if (entry.Source >= IsaInterruptCount || assignedSources[entry.Source])
				return IoApicRoutingError.InvalidOverride;

			for (var previous = 0; previous < index; previous++)
			{
				if (overrides[previous].GlobalSystemInterrupt == entry.GlobalSystemInterrupt)
					return IoApicRoutingError.InvalidOverride;
			}

			var found = false;
			for (var controller = 0; controller < controllers.Length; controller++)
				found |= controllers[controller].Contains(entry.GlobalSystemInterrupt);

			if (!found)
				return IoApicRoutingError.MissingOverrideTarget;

			assignedSources[entry.Source] = true;
			isaInterrupts[entry.Source] = entry.GlobalSystemInterrupt;
		}

		var globalInterrupts = new uint[count];
		var vectors = new byte[count];
		var vectorIndices = new int[256];
		var nextVector = FirstDeviceVector + 1;
		var nextEntry = 0;
		var hasTimer = false;
		foreach (var controller in controllers)
		{
			for (var pin = 0u; pin < controller.RedirectionCount; pin++)
			{
				var globalInterrupt = controller.GlobalSystemInterruptBase + pin;
				var vector = globalInterrupt == isaInterrupts[0] ? FirstDeviceVector : nextVector++;
				if (vector == FirstDeviceVector)
					hasTimer = true;

				globalInterrupts[nextEntry] = globalInterrupt;
				vectors[nextEntry] = (byte)vector;
				vectorIndices[vector] = nextEntry + 1;
				nextEntry++;
			}
		}

		if (!hasTimer)
			return IoApicRoutingError.MissingTimer;

		map = new IoApicRoutingMap(globalInterrupts, vectors, vectorIndices, isaInterrupts);
		return IoApicRoutingError.None;
	}
}
