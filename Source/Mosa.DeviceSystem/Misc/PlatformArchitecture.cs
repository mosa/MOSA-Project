// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceSystem.Misc;

[Flags]
public enum PlatformArchitecture
{
	None = 0,
	X86 = 1 << 0,
	X64 = 1 << 1,
	X86AndX64 = X86 | X64,
	ARM32 = 1 << 2,
	ARM64 = 1 << 3,
	ARM = ARM32 | ARM64,
	RISCV64 = 1 << 4,
	All = X86AndX64 | ARM | RISCV64
}
