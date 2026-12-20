// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;
using System.IO;
using Mosa.DeviceSystem.Graphics;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.Graphical;

public static class Desktop
{
	private const int Width = 1280;
	private const int Height = 720;
	private const int RowSize = Width * 3;

	public static void Start()
	{
		var service = Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>();
		var device = service?.GetFirstDevice<IGraphicsDevice>();
		var graphics = device?.DeviceDriver as IGraphicsDevice;
		if (graphics == null)
			Fail("Nova requires a supported graphics device.");

		var data = File.ReadAllBytes("NOVA.BMP");
		if (data == null)
			Fail("Nova background NOVA.BMP is missing from the disk image.");

		if (data.Length < 54 || data[0] != 'B' || data[1] != 'M'
			|| Read32(data, 14) < 40 || Read32(data, 18) != Width || Read32(data, 22) != Height
			|| data[26] != 1 || data[27] != 0 || data[28] != 24 || data[29] != 0 || Read32(data, 30) != 0)
			Fail("Nova background must be an uncompressed 1280x720 24-bit BMP.");

		var offset = Read32(data, 10);
		if (offset < 54 || offset > data.Length || data.Length - offset < RowSize * Height)
			Fail("Nova background bitmap is truncated.");

		graphics.SetMode(Width, Height);
		var frame = graphics.FrameBuffer;
		if (frame == null || frame.Width < Width || frame.Height < Height)
			Fail("Nova could not set the 1280x720 graphics mode.");

		for (var y = 0; y < Height; y++)
		{
			var row = offset + (Height - 1 - y) * RowSize;
			for (var x = 0; x < Width; x++)
			{
				var pixel = row + x * 3;
				var color = 0xFF000000u | (uint)data[pixel + 2] << 16 | (uint)data[pixel + 1] << 8 | data[pixel];
				frame.SetPixel(color, (uint)x, (uint)y);
			}
		}

		graphics.Update(0, 0, Width, Height);
		Debug.WriteLine("Nova desktop background displayed.");
		for (; ; )
			HAL.Yield();
	}

	[DoesNotReturn]
	private static void Fail(string message)
	{
		System.Console.WriteLine(message);
		Debug.Enable();
		HAL.Abort(message);
	}

	private static int Read32(byte[] data, int offset) =>
		data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16 | data[offset + 3] << 24;
}
