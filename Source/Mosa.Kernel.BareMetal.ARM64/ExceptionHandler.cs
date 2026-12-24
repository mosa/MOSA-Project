// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM64;

public static class ExceptionHandler
{
	[NoSafePoint]
	public static void Dispatch(ulong vector, ulong syndrome, ulong faultAddress, ulong returnAddress)
	{
		Debug.Write("M1 E arm64.exception vector=0x");
		Debug.Write(new Hex8(vector));
		Debug.Write(" esr=0x");
		Debug.Write(new Hex8(syndrome));
		Debug.Write(" far=0x");
		Debug.Write(new Hex8(faultAddress));
		Debug.Write(" elr=0x");
		Debug.Write(new Hex8(returnAddress));
		Debug.WriteLine();
		Debug.Fatal();
	}
}
