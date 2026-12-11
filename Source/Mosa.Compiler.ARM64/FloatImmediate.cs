// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.ARM64;

public static class FloatImmediate
{
	public static bool TryEncode(float value, out byte immediate)
	{
		var bits = unchecked((uint)BitConverter.SingleToInt32Bits(value));
		var encoded = ((bits >> 24) & 0x80) | ((bits >> 23) & 0x40) | ((bits >> 19) & 0x3F);
		var exponent = (encoded & 0x40) == 0 ? 0x40000000u : 0x3E000000u;
		var expanded = ((encoded & 0x80) << 24) | exponent | ((encoded & 0x3F) << 19);
		immediate = (byte)encoded;
		return bits == expanded;
	}

	public static bool TryEncode(double value, out byte immediate)
	{
		var bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(value));
		var encoded = ((bits >> 56) & 0x80) | ((bits >> 55) & 0x40) | ((bits >> 48) & 0x3F);
		var exponent = (encoded & 0x40) == 0 ? 0x4000000000000000ul : 0x3FC0000000000000ul;
		var expanded = ((encoded & 0x80) << 56) | exponent | ((encoded & 0x3F) << 48);
		immediate = (byte)encoded;
		return bits == expanded;
	}
}
