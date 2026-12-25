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

		if (!NovaBitmap.TryCreate(data, out var bitmap, out var truncated))
			Fail(truncated ? "Nova background bitmap is truncated." : "Nova background must be an uncompressed 1280x720 24-bit BMP.");

		graphics.SetMode(Width, Height);
		var frame = graphics.FrameBuffer;
		if (frame == null || frame.Width < Width || frame.Height < Height)
			Fail("Nova could not set the 1280x720 graphics mode.");

		for (var y = 0; y < Height; y++)
			for (var x = 0; x < Width; x++)
				frame.SetPixel(bitmap.GetPixel(x, y), (uint)x, (uint)y);

		graphics.Update(0, 0, Width, Height);
		Debug.WriteLineM1("I", "nova", "desktop.background.displayed");
		for (; ; )
			HAL.Yield();
	}

	[DoesNotReturn]
	private static void Fail(string message)
	{
		System.Console.WriteLine(message);
		Debug.Enable();
		Debug.WriteLineM1("E", "nova", "desktop.startup.failed", "message", message);
		HAL.Abort(message);
	}
}
