// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Runtime.RISCV64;

/// <summary>Firmware and linker information captured during RISC-V boot.</summary>
public struct RISCV64BootInfo
{
	public ulong BootHartId;
	public ulong DeviceTreeAddress;
	public ulong ImageEnd;
	public ulong InitialStackAddress;
	public ulong ImageStart;
}
