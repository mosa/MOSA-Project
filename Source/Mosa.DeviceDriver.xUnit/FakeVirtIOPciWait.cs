// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.VirtIO;

namespace Mosa.DeviceDriver.xUnit;

internal sealed class FakeVirtIOPciWait : IVirtIOInitializationWait
{
	public bool Result { get; set; } = true;

	public uint LastMaximumIterations { get; private set; }

	public int Calls { get; private set; }

	public bool WaitUntil(VirtIOStatusCondition condition, uint maximumIterations)
	{
		Calls++;
		LastMaximumIterations = maximumIterations;
		if (!Result)
			return false;
		for (var iteration = 0u; iteration < maximumIterations; iteration++)
			if (condition())
				return true;
		return false;
	}
}
