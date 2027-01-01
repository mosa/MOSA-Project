// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceSystem.HardwareAbstraction;

/// <summary>
/// Platform-independent description of a device interrupt line.
/// </summary>
public readonly struct InterruptDescriptor
{
	public uint GlobalSystemInterrupt { get; }

	public InterruptTrigger Trigger { get; }

	public InterruptPolarity Polarity { get; }

	public InterruptDescriptor(uint globalSystemInterrupt, InterruptTrigger trigger = InterruptTrigger.Edge, InterruptPolarity polarity = InterruptPolarity.ActiveHigh)
	{
		GlobalSystemInterrupt = globalSystemInterrupt;
		Trigger = trigger;
		Polarity = polarity;
	}
}

public enum InterruptTrigger : byte
{
	Edge,
	Level
}

public enum InterruptPolarity : byte
{
	ActiveHigh,
	ActiveLow
}
