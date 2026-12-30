// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.Plug;

namespace Mosa.Kernel.BareMetal;

internal static class StackBoundsPlug
{
	[Plug("Mosa.Runtime.StackBoundsSupport::GetBounds")]
	public static StackFrameBounds GetBounds(Pointer stackFrame)
	{
		var thread = Scheduler.GetCurrentThread();
		if (thread == null)
			return StackFrameBounds.Unknown;

		var address = stackFrame.ToUInt64();
		var bottom = thread.StackBottom.ToUInt64();
		var top = thread.StackTop.ToUInt64();
		return address >= bottom && address < top ? new StackFrameBounds(bottom, top) : StackFrameBounds.Unknown;
	}
}
