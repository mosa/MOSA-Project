// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceSystem.Services;

internal sealed class InterruptDispatch
{
	private readonly List<Device>[] handlers;
	private readonly object sync = new();

	internal InterruptDispatch(int interruptCount)
	{
		handlers = new List<Device>[interruptCount];
		for (var index = 0; index < handlers.Length; index++)
			handlers[index] = new List<Device>();
	}

	internal void Process(byte irq) => Process(irq, true);

	internal void ProcessDeferred(byte irq) => Process(irq, false);

	private void Process(byte irq, bool disableInterrupts)
	{
		var state = disableInterrupts ? HAL.SaveAndDisableInterrupts() : 0;
		try
		{
			lock (sync)
			{
				foreach (var device in handlers[irq])
					device.DeviceDriver.OnInterrupt();
			}
		}
		finally
		{
			if (disableInterrupts)
				HAL.RestoreInterrupts(state);
		}
	}

	internal void Add(byte irq, Device device)
	{
		var state = HAL.SaveAndDisableInterrupts();
		try
		{
			lock (sync)
				handlers[irq].Add(device);
		}
		finally
		{
			HAL.RestoreInterrupts(state);
		}
	}

	internal void Remove(byte irq, Device device)
	{
		var state = HAL.SaveAndDisableInterrupts();
		try
		{
			lock (sync)
			{
				var list = handlers[irq];
				for (var index = 0; index < list.Count; index++)
				{
					if (ReferenceEquals(list[index], device))
					{
						list.RemoveAt(index);
						break;
					}
				}
			}
		}
		finally
		{
			HAL.RestoreInterrupts(state);
		}
	}
}
