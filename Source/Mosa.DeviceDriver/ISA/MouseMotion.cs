// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.ISA;

internal static class MouseMotion
{
	internal static uint Apply(uint position, int delta, uint extent)
	{
		var maximum = extent == 0 ? 0L : extent - 1L;

		return (uint)Math.Clamp((long)position + delta, 0, maximum);
	}
}
