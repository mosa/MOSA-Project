// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

/// <summary>A validated CPU-accessible 32-bit linear XRGB framebuffer supplied by the platform.</summary>
public readonly struct LinearFramebufferInfo
{
	public Pointer Address { get; }
	public uint Width { get; }
	public uint Height { get; }
	public uint Pitch { get; }
	public byte RedShift { get; }
	public byte GreenShift { get; }
	public byte BlueShift { get; }
	public ulong Size => (ulong)Pitch * Height;

	public LinearFramebufferInfo(Pointer address, uint width, uint height, uint pitch,
		byte redShift = 16, byte greenShift = 8, byte blueShift = 0)
	{
		Address = address;
		Width = width;
		Height = height;
		Pitch = pitch;
		RedShift = redShift;
		GreenShift = greenShift;
		BlueShift = blueShift;
	}

	public bool IsValid()
	{
		if (Address.IsNull || Width == 0 || Height == 0 || Width > 16384 || Height > 16384 ||
			Pitch < (ulong)Width * 4 || Size > uint.MaxValue || Size - 1 > ulong.MaxValue - Address.ToUInt64())
			return false;
		return RedShift == 16 && GreenShift == 8 && BlueShift == 0;
	}
}
