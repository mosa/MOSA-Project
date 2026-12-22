// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

/// <summary>
/// GDT
/// </summary>
public static class SSE
{
	[NoSafePoint]
	public static void Setup()
	{
		Native.SetCR0(Native.GetCR0() & ~4UL | 0x2);
		Native.SetCR4(Native.GetCR4() | 0x600);
	}
}
