// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Reads a consistent snapshot of VirtIO device configuration space.
/// </summary>
public static class VirtIOConfiguration
{
	public const int DefaultRetries = 4;

	public static bool TryReadUInt64(IVirtIOTransport transport, uint offset, out ulong value, int retries = DefaultRetries)
	{
		if (transport == null)
			throw new ArgumentNullException(nameof(transport));
		if (retries <= 0)
			throw new ArgumentOutOfRangeException(nameof(retries));
		if ((offset & 3) != 0 || offset > uint.MaxValue - 4)
			throw new ArgumentOutOfRangeException(nameof(offset));

		for (var attempt = 0; attempt < retries; attempt++)
		{
			var before = transport.ReadConfigGeneration();
			var low = transport.ReadConfig32(offset);
			var high = transport.ReadConfig32(offset + 4);
			var after = transport.ReadConfigGeneration();
			if (before == after)
			{
				value = low | (ulong)high << 32;
				return true;
			}
		}

		value = 0;
		return false;
	}

	public static bool TryReadUInt32(IVirtIOTransport transport, uint offset, out uint value, int retries = DefaultRetries)
	{
		if (transport == null)
			throw new ArgumentNullException(nameof(transport));
		if (retries <= 0)
			throw new ArgumentOutOfRangeException(nameof(retries));

		for (var attempt = 0; attempt < retries; attempt++)
		{
			var before = transport.ReadConfigGeneration();
			value = transport.ReadConfig32(offset);
			var after = transport.ReadConfigGeneration();
			if (before == after)
				return true;
		}

		value = 0;
		return false;
	}

	public static bool TryReadBytes(IVirtIOTransport transport, uint offset, byte[] buffer, int retries = DefaultRetries)
	{
		if (transport == null)
			throw new ArgumentNullException(nameof(transport));
		if (buffer == null)
			throw new ArgumentNullException(nameof(buffer));
		if (retries <= 0)
			throw new ArgumentOutOfRangeException(nameof(retries));
		if (buffer.Length != 0 && (uint)buffer.Length - 1 > uint.MaxValue - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));

		for (var attempt = 0; attempt < retries; attempt++)
		{
			var before = transport.ReadConfigGeneration();
			for (var index = 0; index < buffer.Length; index++)
				buffer[index] = transport.ReadConfig8(offset + (uint)index);
			var after = transport.ReadConfigGeneration();
			if (before == after)
				return true;
		}

		return false;
	}
}
