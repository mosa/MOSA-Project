// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceSystem.Services;

internal sealed class InterruptDispatch
{
	private readonly Device[][] handlers;
	private readonly object sync = new();

	internal InterruptDispatch(int interruptCount)
	{
		handlers = new Device[interruptCount][];
		for (var index = 0; index < handlers.Length; index++)
			handlers[index] = System.Array.Empty<Device>();
	}

	internal void Process(byte irq) => Process(irq, true);

	[Mosa.Runtime.NoSafePoint]
	internal void ProcessTopHalf(byte irq)
	{
		var state = HAL.SaveAndDisableInterrupts();
		try
		{
			var devices = handlers[irq];
			for (var index = 0; index < devices.Length; index++)
				devices[index].DeviceDriver.OnInterrupt();
		}
		finally
		{
			HAL.RestoreInterrupts(state);
		}
	}

	internal void ProcessDeferred(byte irq)
	{
		var devices = handlers[irq];
		for (var index = 0; index < devices.Length; index++)
			devices[index].DeviceDriver.OnDeferredInterrupt();
	}

	private void Process(byte irq, bool disableInterrupts)
	{
		var state = disableInterrupts ? HAL.SaveAndDisableInterrupts() : 0;
		try
		{
			lock (sync)
			{
				var devices = handlers[irq];
				for (var index = 0; index < devices.Length; index++)
					devices[index].DeviceDriver.OnInterrupt();
			}
		}
		finally
		{
			if (disableInterrupts)
				HAL.RestoreInterrupts(state);
		}
	}

	internal void AddStarted(byte irq, Device device)
	{
		Add(irq, device);

		if (device.Status == DeviceStatus.Online)
			device.DeviceDriver.OnInterruptRegistered();
	}

	internal void Add(byte irq, Device device)
	{
		var state = HAL.SaveAndDisableInterrupts();
		try
		{
			lock (sync)
			{
				var devices = handlers[irq];
				var updated = new Device[devices.Length + 1];
				for (var index = 0; index < devices.Length; index++)
					updated[index] = devices[index];
				updated[devices.Length] = device;
				handlers[irq] = updated;
			}
		}
		finally
		{
			HAL.RestoreInterrupts(state);
		}
	}

	internal bool HasHandlers(byte irq) => handlers[irq].Length != 0;

	internal void Remove(byte irq, Device device)
	{
		var state = HAL.SaveAndDisableInterrupts();
		try
		{
			lock (sync)
			{
				var devices = handlers[irq];
				for (var index = 0; index < devices.Length; index++)
				{
					if (!ReferenceEquals(devices[index], device))
						continue;

					var updated = new Device[devices.Length - 1];
					var targetIndex = 0;
					for (var sourceIndex = 0; sourceIndex < devices.Length; sourceIndex++)
						if (sourceIndex != index)
							updated[targetIndex++] = devices[sourceIndex];
					handlers[irq] = updated;
					break;
				}
			}
		}
		finally
		{
			HAL.RestoreInterrupts(state);
		}
	}
}
