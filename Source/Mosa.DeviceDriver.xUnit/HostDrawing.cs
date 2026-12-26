// Copyright (c) MOSA Project. Licensed under the New BSD License.

global using Color = Mosa.DeviceDriver.xUnit.HostDrawing.Color;

namespace Mosa.DeviceDriver.xUnit.HostDrawing;

/// <summary>
/// Host-only subset of MOSA Color used by the linked FrameBuffer32 source.
/// </summary>
public readonly struct Color
{
	private readonly int argb;

	private Color(int argb)
	{
		this.argb = argb;
		A = (byte)(argb >> 24);
		R = (byte)(argb >> 16);
		G = (byte)(argb >> 8);
		B = (byte)argb;
	}

	private Color(byte alpha, byte red, byte green, byte blue)
	{
		A = alpha;
		R = red;
		G = green;
		B = blue;
		argb = ToArgb(alpha, red, green, blue);
	}

	public byte A { get; }

	public byte R { get; }

	public byte G { get; }

	public byte B { get; }

	public static Color FromArgb(int argb) => new Color(argb);

	public static int ToArgb(byte red, byte green, byte blue) => ToArgb(255, red, green, blue);

	public static int ToArgb(byte alpha, byte red, byte green, byte blue) => unchecked((int)((uint)alpha << 24 | (uint)red << 16 | (uint)green << 8 | blue));
}
