// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.GC;

/// <summary>
/// Recognizes poll-page faults at compiler-emitted polling instructions.
/// The platform must supply the original fault address, error code and instruction pointer.
/// </summary>
[NoSafePoint]
[NoManagedAllocation]
public static class GCPollFault
{
	public static bool IsPollFault(Pointer address, ulong errorCode, Pointer instructionPointer)
	{
		if (address.ToUInt64() != GCPollPage.Address || errorCode != 0 || !GCSafePoint.IsStopRequested)
			return false;

		var table = Intrinsic.GetGCPollSiteTable();
		var count = table.LoadPointer().ToUInt64();
		table += Pointer.Size;

		for (var index = 0ul; index < count; index++)
		{
			if (table.LoadPointer() == instructionPointer)
				return true;

			table += Pointer.Size;
		}

		return false;
	}
}
