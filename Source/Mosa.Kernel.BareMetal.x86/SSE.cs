// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

/// <summary>
/// GDT
/// </summary>
public static class SSE
{
	public static void Setup()
	{
		const uint requiredFeatures = (1u << 24) | (1u << 25);
		if ((Native.CpuIdEDX(1, 0) & requiredFeatures) != requiredFeatures)
		{
			Debug.WriteLine("x86.SSE: FXSAVE and SSE support required");
			Debug.Fatal();
		}
		Native.SetCR0((Native.GetCR0() & ~0xCu) | 0x22);
		Native.SetCR4(Native.GetCR4() | 0x600);
	}
}
