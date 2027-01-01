// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.MultibootSpecification;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public static class Multiboot
{
	public static MultibootV1 V1 { get; private set; }

	public static MultibootV2 V2 { get; private set; }

	public static PvhStartInfo Pvh { get; private set; }

	public static BootProtocol Protocol { get; private set; }

	public static bool IsAvailable => Protocol != BootProtocol.None;

	public static Pointer CommandLinePointer => Protocol == BootProtocol.Pvh ? Pvh.CommandLine : V1.IsAvailable ? V1.CommandLine : V2.CommandLine;

	public static void Setup(Pointer location, uint magic)
	{
		var isV1 = magic == MultibootV1.Magic && !location.IsNull;
		var isV2 = magic == MultibootV2.Magic && !location.IsNull;
		V1 = new MultibootV1(isV1 ? location : Pointer.Zero);
		V2 = new MultibootV2(isV2 ? location : Pointer.Zero);
		Pvh = new PvhStartInfo(Pointer.Zero);
		Protocol = isV1 ? BootProtocol.MultibootV1 : isV2 ? BootProtocol.MultibootV2 : BootProtocol.None;
	}

	public static void SetupPvh(Pointer location)
	{
		V1 = new MultibootV1(Pointer.Zero);
		V2 = new MultibootV2(Pointer.Zero);
		Pvh = new PvhStartInfo(location);
		Protocol = Pvh.IsAvailable ? BootProtocol.Pvh : BootProtocol.None;
	}
}
