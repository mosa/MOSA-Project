// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class Page
{
	public static uint Shift => Platform.PageTable.GetPageShift();

	public static uint Size => (uint)(1 << (int)Shift);

	public static ulong Mask => ~(Size - 1);

	public static Pointer ClearPage(Pointer page)
	{
		for (var offset = 0u; offset < Size; offset += sizeof(uint))
		{
			page.Store32(offset, 0);
		}

		return page;
	}
}
