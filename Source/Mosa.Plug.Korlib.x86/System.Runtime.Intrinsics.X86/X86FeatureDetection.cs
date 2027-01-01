// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.x86;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class X86FeatureDetection
{
	public static bool IsPopcntSupported()
	{
		return Native.CpuIdEAX(0, 0) >= 1 && (Native.CpuIdECX(1, 0) & (1u << 23)) != 0;
	}

	public static bool IsLzcntSupported()
	{
		return Native.CpuIdEAX(0x80000000, 0) >= 0x80000001 && (Native.CpuIdECX(0x80000001, 0) & (1u << 5)) != 0;
	}

	public static bool IsBmi1Supported()
	{
		return Native.CpuIdEAX(0, 0) >= 7 && (Native.CpuIdEBX(7, 0) & (1u << 3)) != 0;
	}

	public static bool IsBmi2Supported()
	{
		return Native.CpuIdEAX(0, 0) >= 7 && (Native.CpuIdEBX(7, 0) & (1u << 8)) != 0;
	}

	public static bool IsRdSeedSupported()
	{
		return Native.CpuIdEAX(0, 0) >= 7 && (Native.CpuIdEBX(7, 0) & (1u << 18)) != 0;
	}
}
