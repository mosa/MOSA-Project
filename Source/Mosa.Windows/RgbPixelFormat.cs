// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Describes the non-overlapping RGB channels of a 32-bit display pixel.</summary>
public readonly struct RgbPixelFormat
{
	private readonly int redShift, redBits, greenShift, greenBits, blueShift, blueBits;
	public bool IsValid { get; }

	public static bool IsSupported(int redShift, int redBits, int greenShift, int greenBits, int blueShift, int blueBits)
	{
		if (!IsValidChannel(redShift, redBits) || !IsValidChannel(greenShift, greenBits) || !IsValidChannel(blueShift, blueBits))
			return false;
		var red = ((1u << redBits) - 1) << redShift;
		var green = ((1u << greenBits) - 1) << greenShift;
		var blue = ((1u << blueBits) - 1) << blueShift;
		return (red & green) == 0 && (red & blue) == 0 && (green & blue) == 0;
	}

	public RgbPixelFormat(int redShift, int redBits, int greenShift, int greenBits, int blueShift, int blueBits)
	{
		var red = Mask(redShift, redBits);
		var green = Mask(greenShift, greenBits);
		var blue = Mask(blueShift, blueBits);
		if ((red & green) != 0 || (red & blue) != 0 || (green & blue) != 0)
			throw new ArgumentException("RGB channels overlap.");
		this.redShift = redShift;
		this.redBits = redBits;
		this.greenShift = greenShift;
		this.greenBits = greenBits;
		this.blueShift = blueShift;
		this.blueBits = blueBits;
		IsValid = true;
	}

	public uint Convert(uint argb)
	{
		if (redBits == 8 && greenBits == 8 && blueBits == 8 && redShift == 16 && greenShift == 8 && blueShift == 0)
			return argb & 0x00FFFFFF;
		return Scale((argb >> 16) & 255, redBits) << redShift
			| Scale((argb >> 8) & 255, greenBits) << greenShift
		| Scale(argb & 255, blueBits) << blueShift;
	}

	private static uint Mask(int shift, int bits)
	{
		if (!IsValidChannel(shift, bits))
			throw new ArgumentOutOfRangeException();
		return ((1u << bits) - 1) << shift;
	}

	private static bool IsValidChannel(int shift, int bits) => bits > 0 && bits <= 8 && shift >= 0 && shift <= 32 - bits;

	private static uint Scale(uint value, int bits) => bits == 8 ? value : (value * ((1u << bits) - 1) + 127) / 255;
}
