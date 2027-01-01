// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.VMware;

internal sealed class VMXNET3EventQueue
{
	// Revision 1 driver-shared event cause follows the three variable-length configuration descriptors.
	internal const uint SharedEventOffset = 696;
	private readonly int[] pending = new int[32];

	[NoSafePoint]
	internal void Capture(uint events)
	{
		for (var index = 0; index < pending.Length; index++)
		{
			if ((events & (1u << index)) != 0)
				Interlocked.Exchange(ref pending[index], 1);
		}
	}

	internal uint Drain()
	{
		var events = 0u;

		for (var index = 0; index < pending.Length; index++)
		{
			if (Interlocked.Exchange(ref pending[index], 0) != 0)
				events |= 1u << index;
		}

		return events;
	}
}
