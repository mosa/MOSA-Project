// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.x86;

[NoSafePoint]
[NoManagedAllocation]
public static class GCPollFault
{
	public static bool IsPollFault(uint address, uint errorCode, uint instructionPointer)
	{
		return GC.GCPollFault.IsPollFault(new Pointer(address), errorCode, new Pointer(instructionPointer));
	}
}
