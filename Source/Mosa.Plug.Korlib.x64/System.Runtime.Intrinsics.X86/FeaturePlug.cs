// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.Runtime.Intrinsics.X86;

internal static class FeaturePlug
{
	[Plug("System.Runtime.Intrinsics.X86.Bmi1::get_IsSupported")]
	internal static bool Bmi1IsSupported() => X64FeatureDetection.IsBmi1Supported();

	[Plug("System.Runtime.Intrinsics.X86.Bmi1+X64::get_IsSupported")]
	internal static bool Bmi1X64IsSupported() => X64FeatureDetection.IsBmi1Supported();

	[Plug("System.Runtime.Intrinsics.X86.Bmi2::get_IsSupported")]
	internal static bool Bmi2IsSupported() => X64FeatureDetection.IsBmi2Supported();

	[Plug("System.Runtime.Intrinsics.X86.Bmi2+X64::get_IsSupported")]
	internal static bool Bmi2X64IsSupported() => X64FeatureDetection.IsBmi2Supported();

	[Plug("System.Runtime.Intrinsics.X86.Lzcnt::get_IsSupported")]
	internal static bool LzcntIsSupported() => X64FeatureDetection.IsLzcntSupported();

	[Plug("System.Runtime.Intrinsics.X86.Lzcnt+X64::get_IsSupported")]
	internal static bool LzcntX64IsSupported() => X64FeatureDetection.IsLzcntSupported();

	[Plug("System.Runtime.Intrinsics.X86.Popcnt::get_IsSupported")]
	internal static bool PopcntIsSupported() => X64FeatureDetection.IsPopcntSupported();

	[Plug("System.Runtime.Intrinsics.X86.Popcnt+X64::get_IsSupported")]
	internal static bool PopcntX64IsSupported() => X64FeatureDetection.IsPopcntSupported();

	[Plug("System.Runtime.Intrinsics.X86.RdSeed::get_IsSupported")]
	internal static bool RdSeedIsSupported() => X64FeatureDetection.IsRdSeedSupported();

	[Plug("System.Runtime.Intrinsics.X86.RdSeed+X64::get_IsSupported")]
	internal static bool RdSeedX64IsSupported() => X64FeatureDetection.IsRdSeedSupported();
}
