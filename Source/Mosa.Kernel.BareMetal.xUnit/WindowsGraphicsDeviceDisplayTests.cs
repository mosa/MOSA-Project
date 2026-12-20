// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Graphics;
using Mosa.Windows;
using Xunit;

namespace Mosa.DeviceSystem.Graphics
{
	public sealed class FrameBuffer32
	{
		private readonly uint[] pixels;
		public uint Width { get; }
		public uint Height { get; }

		public FrameBuffer32(uint width, uint height)
		{
			Width = width;
			Height = height;
			pixels = new uint[width * height];
		}

		public void SetPixel(uint color, uint x, uint y) => pixels[y * Width + x] = color;
		public uint GetPixel(uint x, uint y) => pixels[y * Width + x];
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public class WindowsGraphicsDeviceDisplayTests
	{
		private sealed class Device : IGraphicsDevice
		{
			public FrameBuffer32 FrameBuffer { get; private set; }
			public int Updates { get; private set; }
			public uint X, Y, Width, Height;
			public readonly System.Collections.Generic.List<(uint X, uint Y, uint Width, uint Height)> Regions = new();
			public Action OnUpdate;
			public void SetMode(uint width, uint height) => FrameBuffer = new FrameBuffer32(width, height);
			public void Update(uint x, uint y, uint width, uint height)
			{
				X = x;
				Y = y;
				Width = width;
				Height = height;
				Updates++;
				Regions.Add((x, y, width, height));
				OnUpdate?.Invoke();
			}
			public void Disable() { }
			public void Enable() { }
			public void CopyRectangle(uint x, uint y, uint newX, uint newY, uint width, uint height) => throw new NotSupportedException();
			public bool SupportsHardwareCursor() => false;
			public void DefineCursor(FrameBuffer32 image) => throw new NotSupportedException();
			public void SetCursor(bool visible, uint x, uint y) => throw new NotSupportedException();
		}

		[Fact]
		public void CopiesClippedDamageBeforeOneFullTransfer()
		{
			var device = new Device();
			var display = new GraphicsDeviceDisplay(device, 4, 3, requiresFullFrameTransfer: true);
			var surface = new Surface(4, 3, 4);
			surface.Fill(0, 0, 4, 3, 0xFF112233);
			var regions = new[] { new Rectangle(-2, 0, 3, 1), new Rectangle(3, 2, 3, 3) };
			display.Present(surface, regions, regions.Length);
			Assert.Equal(0xFF112233u, device.FrameBuffer.GetPixel(0, 0));
			Assert.Equal(0xFF112233u, device.FrameBuffer.GetPixel(3, 2));
			Assert.Equal(0u, device.FrameBuffer.GetPixel(1, 1));
			Assert.Equal(1, device.Updates);
			Assert.Equal((0u, 0u, 4u, 3u), (device.X, device.Y, device.Width, device.Height));
			Assert.Equal(12UL, display.PixelsTransferred);
			display.Present(surface, new[] { new Rectangle(4, 3, 1, 1) }, 1);
			Assert.Equal(1, device.Updates);
			Assert.Equal(12UL, display.PixelsTransferred);
		}

		[Fact]
		public void PartialTransferCopiesAndUpdatesOnlyClippedDamage()
		{
			var device = new Device();
			var display = new GraphicsDeviceDisplay(device, 4, 3, requiresFullFrameTransfer: false);
			var surface = new Surface(3, 3, 3);
			surface.Fill(0, 0, 3, 3, 0xFF112233);
			device.OnUpdate = () =>
			{
				Assert.Equal(0xFF112233u, device.FrameBuffer.GetPixel(0, 0));
				Assert.Equal(0xFF112233u, device.FrameBuffer.GetPixel(2, 2));
			};
			var regions = new[] { new Rectangle(-2, 0, 3, 1), new Rectangle(2, 2, 3, 3), new Rectangle(3, 0, 1, 1) };
			display.Present(surface, regions, regions.Length);
			Assert.Equal(new[] { (0u, 0u, 1u, 1u), (2u, 2u, 1u, 1u) }, device.Regions);
			Assert.Equal(2UL, display.PixelsTransferred);
			Assert.Equal(0xFF112233u, device.FrameBuffer.GetPixel(0, 0));
			Assert.Equal(0xFF112233u, device.FrameBuffer.GetPixel(2, 2));
			Assert.Equal(0u, device.FrameBuffer.GetPixel(1, 1));
			Assert.Equal(0u, device.FrameBuffer.GetPixel(3, 0));
		}
	}
}
