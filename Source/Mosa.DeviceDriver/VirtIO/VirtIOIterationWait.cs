// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Provides a bounded polling wait. The optional pause operation is executed only
/// after an unsuccessful condition check and never extends the iteration bound.
/// </summary>
public sealed class VirtIOIterationWait : IVirtIOInitializationWait
{
	private readonly Action pause;

	public VirtIOIterationWait(Action pause = null)
	{
		this.pause = pause;
	}

	public bool WaitUntil(VirtIOStatusCondition condition, uint maximumIterations)
	{
		if (condition == null)
			throw new ArgumentNullException(nameof(condition));
		if (maximumIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(maximumIterations));

		for (var iteration = 0u; iteration < maximumIterations; iteration++)
		{
			if (condition())
				return true;
			pause?.Invoke();
		}
		return false;
	}
}
