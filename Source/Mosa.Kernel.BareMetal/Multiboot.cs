// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.MultibootSpecification;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public static class Multiboot
{
	public static MultibootV2 V2 { get; private set; }

	public static bool IsAvailable { get; private set; }

	public static Pointer CommandLinePointer => IsAvailable ? V2.CommandLine : Pointer.Zero;

	public static void Setup(Pointer location, uint magic)
	{
		IsAvailable = magic == MultibootV2.Magic && !location.IsNull;
		V2 = new MultibootV2(IsAvailable ? location : Pointer.Zero);
	}
}
