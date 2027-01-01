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
		public void SetPixels(uint[] source, uint x, uint y, int width, int height)
		{
			var index = 0;
			for (var row = 0; row < height; row++)
				for (var column = 0; column < width; column++)
					SetPixel(source[index++], x + (uint)column, y + (uint)row);
		}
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

		private sealed class ResizableDevice : IGraphicsDevice, IResizableGraphicsDevice
		{
			private readonly Device inner = new Device();
			public FrameBuffer32 FrameBuffer => inner.FrameBuffer;
			public bool Pending { get; set; }
			public uint NextWidth { get; set; } = 6;
			public uint NextHeight { get; set; } = 5;
			public void SetMode(uint width, uint height) => inner.SetMode(width, height);
			public bool TryResize()
			{
				if (!Pending) return false;
				Pending = false;
				if (NextWidth != FrameBuffer.Width || NextHeight != FrameBuffer.Height)
					SetMode(NextWidth, NextHeight);
				return true;
			}
			public void Update(uint x, uint y, uint width, uint height) => inner.Update(x, y, width, height);
			public void Disable() => inner.Disable();
			public void Enable() => inner.Enable();
			public void CopyRectangle(uint x, uint y, uint newX, uint newY, uint width, uint height) => inner.CopyRectangle(x, y, newX, newY, width, height);
			public bool SupportsHardwareCursor() => false;
			public void DefineCursor(FrameBuffer32 image) => throw new NotSupportedException();
			public void SetCursor(bool visible, uint x, uint y) => throw new NotSupportedException();
		}

		[Fact]
		public void ResizeReplacesFramebufferAndUpdatesDimensions()
		{
			var device = new ResizableDevice();
			var display = new GraphicsDeviceDisplay(device, 4, 3, true);
			Assert.False(display.TryResize());
			device.Pending = true;
			Assert.True(display.TryResize());
			Assert.Equal((6, 5), (display.Width, display.Height));
			var surface = new Surface(6, 5, 6);
			surface.Fill(0, 0, 6, 5, 0xFF123456);
			display.Present(surface, new[] { new Rectangle(5, 4, 1, 1) }, 1);
			Assert.Equal(0xFF123456u, device.FrameBuffer.GetPixel(5, 4));
			Assert.False(display.TryResize());
			foreach (var size in new[] { (8u, 7u), (4u, 3u), (6u, 5u) })
			{
				device.NextWidth = size.Item1;
				device.NextHeight = size.Item2;
				device.Pending = true;
				Assert.True(display.TryResize());
				Assert.Equal(((int)size.Item1, (int)size.Item2), (display.Width, display.Height));
				Assert.False(display.TryResize());
			}

			var startupDevice = new ResizableDevice { Pending = true };
			var startupDisplay = new GraphicsDeviceDisplay(startupDevice, 4, 3, true);
			Assert.Equal((6, 5), (startupDisplay.Width, startupDisplay.Height));
			Assert.False(startupDisplay.TryResize());
			var compositor = new Compositor(startupDisplay);
			Assert.Equal((6, 5), (compositor.Background.Width, compositor.Background.Height));
		}

		[Fact]
		public void UnchangedFramebufferSizeDoesNotResizeDisplay()
		{
			var device = new ResizableDevice();
			var display = new GraphicsDeviceDisplay(device, 4, 3, true);
			var framebuffer = device.FrameBuffer;
			device.NextWidth = 4;
			device.NextHeight = 3;
			device.Pending = true;

			Assert.False(display.TryResize());
			Assert.Same(framebuffer, device.FrameBuffer);
			Assert.Equal((4, 3), (display.Width, display.Height));
		}

		[Fact]
		public void NonResizableDeviceIgnoresResizePolling()
		{
			var display = new GraphicsDeviceDisplay(new Device(), 4, 3, true);
			Assert.False(display.TryResize());
			Assert.Equal((4, 3), (display.Width, display.Height));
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
