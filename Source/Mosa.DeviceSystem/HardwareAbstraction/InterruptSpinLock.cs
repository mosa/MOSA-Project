// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.DeviceSystem.HardwareAbstraction;

public struct InterruptSpinLock
{
	private int held;

	[NoSafePoint]
	public uint Enter()
	{
		var state = HAL.SaveAndDisableInterrupts();
		while (Interlocked.CompareExchange(ref held, 1, 0) != 0)
			HAL.ServicePendingShootdown();

		return state;
	}

	[NoSafePoint]
	public void Exit(uint state)
	{
		Interlocked.Exchange(ref held, 0);
		HAL.RestoreInterrupts(state);
	}
}
