// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.x64;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class X64FeatureDetection
{
	public static bool IsPopcntSupported()
	{
		return Native.CpuIdRAX(0, 0) >= 1 && (Native.CpuIdRCX(1, 0) & (1UL << 23)) != 0;
	}

	public static bool IsLzcntSupported()
	{
		return Native.CpuIdRAX(0x80000000, 0) >= 0x80000001 && (Native.CpuIdRCX(0x80000001, 0) & (1UL << 5)) != 0;
	}

	public static bool IsBmi1Supported()
	{
		return Native.CpuIdRAX(0, 0) >= 7 && (Native.CpuIdRBX(7, 0) & (1UL << 3)) != 0;
	}

	public static bool IsBmi2Supported()
	{
		return Native.CpuIdRAX(0, 0) >= 7 && (Native.CpuIdRBX(7, 0) & (1UL << 8)) != 0;
	}

	public static bool IsRdSeedSupported()
	{
		return Native.CpuIdRAX(0, 0) >= 7 && (Native.CpuIdRBX(7, 0) & (1UL << 18)) != 0;
	}
}
