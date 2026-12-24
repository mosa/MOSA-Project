// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.ARM64;

public static class LimineBoot
{
	private static Pointer framebufferResponse;

	internal static Pointer FramebufferResponse => framebufferResponse;

	public static void InitializeFramebufferResponse(ulong request)
	{
		framebufferResponse = request == 0 ? Pointer.Zero : new Pointer(request).LoadPointer(40);
	}
}
