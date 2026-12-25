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
	public static bool Contains(CpuFeature available, CpuFeature required) => (available & required) == required;
}
