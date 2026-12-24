// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM64;

public static class ExceptionHandler
{
	[NoSafePoint]
	public static void Dispatch(Pointer context) => InterruptController.Dispatch(context);
}
