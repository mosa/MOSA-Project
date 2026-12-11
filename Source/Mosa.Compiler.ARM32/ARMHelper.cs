// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.ARM32;

public static class ARMHelper
{
	public static bool CalculateRotatedImmediateValue(uint value, out uint immediate, out byte rotation4, out byte imm8)
	{
		for (byte rotation = 0; rotation < 16; rotation++)
		{
			var shift = rotation * 2;
			var rotated = shift == 0 ? value : (value << shift) | (value >> (32 - shift));
			if (rotated <= byte.MaxValue)
			{
				rotation4 = rotation;
				imm8 = (byte)rotated;
				immediate = rotated | ((uint)rotation << 8);
				return true;
			}
		}

		rotation4 = 0;
		imm8 = 0;
		immediate = 0;
		return false;
	}

	public static bool IsVfpOffset(Mosa.Compiler.Framework.Operand operand)
	{
		if (!operand.IsResolvedConstant || (!operand.IsInteger && !operand.IsOnStack))
			return false;

		var offset = operand.IsInt32 ? operand.ConstantSigned32 : operand.ConstantSigned64;
		return offset >= -1020 && offset <= 1020 && offset % 4 == 0;
	}

	public static byte GetVfpImmediate(Mosa.Compiler.Framework.Operand operand)
	{
		return (byte)(Math.Abs((long)operand.ConstantSigned32) >> 2);
	}

	public static bool CalculateAddressOffset(int offset, int immediateBits, out uint magnitude, out bool upDirection)
	{
		if (immediateBits <= 0 || immediateBits > 31)
			throw new ArgumentOutOfRangeException(nameof(immediateBits));

		upDirection = offset >= 0;
		magnitude = (uint)Math.Abs((long)offset);

		return magnitude <= (1UL << immediateBits) - 1;
	}
}
