// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class FeaturePlug
{
	[Plug("System.Runtime.Intrinsics.X86.Bmi1::get_IsSupported")]
	internal static bool Bmi1IsSupported() => X86FeatureDetection.IsBmi1Supported();

	[Plug("System.Runtime.Intrinsics.X86.Bmi1+X64::get_IsSupported")]
	internal static bool Bmi1X64IsSupported() => false;

	[Plug("System.Runtime.Intrinsics.X86.Bmi2::get_IsSupported")]
	internal static bool Bmi2IsSupported() => X86FeatureDetection.IsBmi2Supported();

	[Plug("System.Runtime.Intrinsics.X86.Bmi2+X64::get_IsSupported")]
	internal static bool Bmi2X64IsSupported() => false;

	[Plug("System.Runtime.Intrinsics.X86.Lzcnt::get_IsSupported")]
	internal static bool LzcntIsSupported() => X86FeatureDetection.IsLzcntSupported();

	[Plug("System.Runtime.Intrinsics.X86.Lzcnt+X64::get_IsSupported")]
	internal static bool LzcntX64IsSupported() => false;

	[Plug("System.Runtime.Intrinsics.X86.Popcnt::get_IsSupported")]
	internal static bool PopcntIsSupported() => X86FeatureDetection.IsPopcntSupported();

	[Plug("System.Runtime.Intrinsics.X86.Popcnt+X64::get_IsSupported")]
	internal static bool PopcntX64IsSupported() => false;

	[Plug("System.Runtime.Intrinsics.X86.RdSeed::get_IsSupported")]
	internal static bool RdSeedIsSupported() => X86FeatureDetection.IsRdSeedSupported();

	[Plug("System.Runtime.Intrinsics.X86.RdSeed+X64::get_IsSupported")]
	internal static bool RdSeedX64IsSupported() => false;
}
