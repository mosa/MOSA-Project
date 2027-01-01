// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceSystem.Services;

internal sealed class InterruptDispatch
{
	private readonly Device[][] handlers;
	private readonly object sync = new();
	private int irqLock;

	internal InterruptDispatch(int interruptCount)
	{
		handlers = new Device[interruptCount][];
		for (var index = 0; index < handlers.Length; index++)
			handlers[index] = System.Array.Empty<Device>();
	}

	internal void Process(byte irq) => ProcessTopHalf(irq);

	[Mosa.Runtime.NoSafePoint]
	internal bool ProcessTopHalf(byte irq)
	{
		var state = LockIrqs();
		try
		{
			var devices = handlers[irq];
			var claimed = false;
			for (var index = 0; index < devices.Length; index++)
				claimed |= devices[index].DeviceDriver.OnInterrupt();

			return claimed;
		}
		finally
		{
			UnlockIrqs(state);
		}
	}

	internal void ProcessDeferred(byte irq)
	{
		Device[] devices;
		var state = LockIrqs();
		try
		{
			devices = handlers[irq];
		}
		finally
		{
			UnlockIrqs(state);
		}

		for (var index = 0; index < devices.Length; index++)
			devices[index].DeviceDriver.OnDeferredInterrupt();
	}

	internal void AddStarted(byte irq, Device device)
	{
		Add(irq, device);
		var completed = false;
		try
		{
			if (device.Status == DeviceStatus.Online)
				device.DeviceDriver.OnInterruptRegistered();

			completed = true;
		}
		finally
		{
			if (!completed)
				Remove(irq, device);
		}
	}

	internal void Add(byte irq, Device device)
	{
		lock (sync)
		{
			var devices = handlers[irq];
			var updated = new Device[devices.Length + 1];
			for (var index = 0; index < devices.Length; index++)
				updated[index] = devices[index];
			updated[devices.Length] = device;

			var state = LockIrqs();
			try
			{
				handlers[irq] = updated;
			}
			finally
			{
				UnlockIrqs(state);
			}
		}
	}

	internal bool HasHandlers(byte irq)
	{
		var state = LockIrqs();
		try
		{
			return handlers[irq].Length != 0;
		}
		finally
		{
			UnlockIrqs(state);
		}
	}

	internal void Remove(byte irq, Device device)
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

				var state = LockIrqs();
				try
				{
					handlers[irq] = updated;
				}
				finally
				{
					UnlockIrqs(state);
				}

				break;
			}
		}
	}

	[Mosa.Runtime.NoSafePoint]
	private uint LockIrqs()
	{
		var state = HAL.SaveAndDisableInterrupts();
		while (Interlocked.CompareExchange(ref irqLock, 1, 0) != 0)
			HAL.ServicePendingShootdown();
		return state;
	}

	[Mosa.Runtime.NoSafePoint]
	private void UnlockIrqs(uint state)
	{
		Interlocked.Exchange(ref irqLock, 0);
		HAL.RestoreInterrupts(state);
	}
}
