// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.GC;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x86;

[NoSafePoint]
[NoManagedAllocation]
public static class GCPollFault
{
	public static bool IsPollFault(uint address, uint errorCode, uint instructionPointer)
	{
		if (address != GCPollPage.Address || errorCode != 0 || !GCSafePoint.IsStopRequested)
			return false;

		var table = Intrinsic.GetGCPollSiteTable();
		var count = table.Load32();
		table += Pointer.Size;

		for (var index = 0u; index < count; index++)
		{
			if (table.Load32() == instructionPointer)
				return true;

			table += Pointer.Size;
		}

		return false;
	}
}
