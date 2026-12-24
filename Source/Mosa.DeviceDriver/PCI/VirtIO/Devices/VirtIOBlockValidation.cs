// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.VirtIO.Devices;

internal static class VirtIOBlockValidation
{
	public static bool IsValidRange(ulong capacity, ulong block, uint count)
		=> block <= capacity && count <= capacity - block;

	public static bool TryGetTransferByteCount(uint sectorCount, uint sectorSize, int bufferLength, out uint byteCount)
	{
		byteCount = 0;
		if (bufferLength < 0 || sectorSize == 0)
			return false;

		var bytes = (ulong)sectorCount * sectorSize;
		if (bytes > int.MaxValue || bytes > (ulong)bufferLength)
			return false;

		byteCount = (uint)bytes;
		return true;
	}

	public static bool IsValidCompletion(uint descriptorId, uint actualLength, uint minimumLength)
		=> descriptorId == 0 && actualLength >= minimumLength;

	public static bool IsSuccessfulStatus(byte status) => status == 0;
}
