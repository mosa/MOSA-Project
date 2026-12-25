// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;

namespace Mosa.Compiler.Framework;

[Flags]
public enum CpuFeature
{
	None = 0,
	Sse41 = 1 << 0,
	Popcnt = 1 << 1,
	Bmi1 = 1 << 2,
	Bmi2 = 1 << 3,
	Avx = 1 << 4,
	Avx2 = 1 << 5,
	All = Sse41 | Popcnt | Bmi1 | Bmi2 | Avx | Avx2
}

public static class CpuFeatures
{
	public static CpuFeature ForGeneration(string generation) => generation switch
	{
		"Core2" or "Base" => CpuFeature.Sse41,
		"SandyBridge" => CpuFeature.Sse41 | CpuFeature.Popcnt | CpuFeature.Avx,
		"Haswell" or "Modern" => CpuFeature.All,
		_ => throw new ArgumentException($"Invalid CPU generation '{generation}'. Accepted values: Core2, SandyBridge, Haswell, Base, Modern.")
	};

	public static CpuFeature ForTarget(MosaSettings settings, string platform)
	{
		var isX86 = string.Equals(platform, "x86", StringComparison.OrdinalIgnoreCase);
		var isX64 = string.Equals(platform, "x64", StringComparison.OrdinalIgnoreCase);

		if (!isX86 && !isX64)
			return CpuFeature.All;

		return ForGeneration(settings.CpuGeneration);
	}

	public static bool Contains(CpuFeature available, CpuFeature required) => (available & required) == required;
}
