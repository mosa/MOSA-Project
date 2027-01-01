// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>Byte-wise fw_cfg access used by the allocation-free directory parser.</summary>
internal interface IRamfbFirmwareAccess
{
	void Select(ushort selector);
	bool TryReadData(out byte value);
}
