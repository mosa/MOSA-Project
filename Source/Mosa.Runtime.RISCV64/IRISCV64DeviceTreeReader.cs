// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.RISCV64;

/// <summary>Byte access used by the bounded device-tree reader.</summary>
public interface IRISCV64DeviceTreeReader
{
	byte Read8(uint offset);
}
