// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Graphics;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.VirtIO.Devices;

/// <summary>
/// A framebuffer-only implementation of the VirtIO GPU device.
/// </summary>
public class VirtIOGPU : BaseDeviceDriver, IGraphicsDevice, IResizableGraphicsDevice
{
	private static class Features
	{
		public const uint InOrder = 1u << (VirtIOFeatures.InOrder & 31);
		public const uint Version1 = 1u << (VirtIOFeatures.Version1 & 31);
	}

	private static class Configuration
	{
		public const byte EventsRead = 0;
		public const byte EventsClear = 4;
		public const byte NumScanOuts = 8;
		public const uint DisplayEvent = 1;
	}

	private static class Queues
	{
		public const ushort Control = 0;
	}

	private static class Commands
	{
		public const uint GetDisplayInfo = 0x0100;
		public const uint ResourceCreate2D = 0x0101;
		public const uint ResourceUnref = 0x0102;
		public const uint SetScanout = 0x0103;
		public const uint ResourceFlush = 0x0104;
		public const uint TransferToHost2D = 0x0105;
		public const uint ResourceAttachBacking = 0x0106;
		public const uint ResponseOkNoData = 0x1100;
		public const uint ResponseOkDisplayInfo = 0x1101;
		public const uint FormatB8G8R8A8Unorm = 1;
	}

	private static class ControlHeader
	{
		public const byte Type = 0;
		public const byte Size = 24;
	}

	private VirtIODevice virtIODevice;
	private Pointer resourceHeader;
	private Pointer backingHeader;
	private Pointer scanoutHeader;
	private Pointer transferHeader;
	private Pointer flushHeader;
	private Pointer frameBufferMemory;
	private uint frameBufferCapacity;
	private uint resourceId;
	private uint scanoutResourceId;
	private uint rejectedWidth;
	private uint rejectedHeight;
	private bool hasRejectedSize;

	public FrameBuffer32 FrameBuffer { get; private set; }

	/// <summary>Reports infrequent display warnings to an optional desktop status console.</summary>
	public Action<string> StatusMessage { get; set; }

	public override void Initialize()
	{
		Device.Name = "VIRTIO_GPU";

		virtIODevice = new VirtIODevice(Device);
		virtIODevice.StartInitialize();

		var supportedFeaturesLow = virtIODevice.ReadDeviceFeatures(0);
		var supportedFeaturesHigh = virtIODevice.ReadDeviceFeatures(1);
		if ((supportedFeaturesHigh & Features.Version1) == 0)
			throw new InvalidOperationException("VirtIO GPU does not support the required VERSION_1 feature");

		virtIODevice.SelectFeatures(0, supportedFeaturesLow & Features.InOrder);
		virtIODevice.SelectFeatures(1, Features.Version1);
		virtIODevice.EndInitialize();

		var scanOuts = virtIODevice.DeviceConfigurationPointer.Read32(virtIODevice.DeviceConfigurationOffset + Configuration.NumScanOuts);
		if (scanOuts == 0)
			throw new InvalidOperationException("VirtIO GPU reports no scanouts");

		resourceHeader = HAL.AllocateDmaMemory(40, 8).Address;
		backingHeader = HAL.AllocateDmaMemory(48, 8).Address;
		scanoutHeader = HAL.AllocateDmaMemory(48, 8).Address;
		transferHeader = HAL.AllocateDmaMemory(56, 8).Address;
		flushHeader = HAL.AllocateDmaMemory(48, 8).Address;
	}

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start()
	{
		virtIODevice.Start();
		Device.Status = DeviceStatus.Online;
	}

	public void SetMode(uint width, uint height)
	{
		if (width == 0 || height == 0 || (ulong)width * height * 4 > uint.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(width), "Invalid VirtIO GPU framebuffer dimensions");

		var frameBufferSize = width * height * 4;
		if (frameBufferSize > frameBufferCapacity)
		{
			// DMA memory cannot currently be freed. Reserve the bounded resize capacity once.
			var capacity = FrameBuffer == null ? frameBufferSize : Math.Max(frameBufferSize, VirtIOGPUResizeLimits.Capacity);
			var memory = HAL.AllocateDmaMemory(capacity, 4096).Address;
			frameBufferMemory = memory;
			frameBufferCapacity = capacity;
		}
		if (resourceId != 0 && resourceId != scanoutResourceId)
			ReleaseResource(resourceId);
		var nextResourceId = scanoutResourceId == 1 ? 2u : 1u;

		InitializeRequest(resourceHeader, 40, Commands.ResourceCreate2D);
		resourceHeader.Store32(24, nextResourceId);
		resourceHeader.Store32(28, Commands.FormatB8G8R8A8Unorm);
		resourceHeader.Store32(32, width);
		resourceHeader.Store32(36, height);
		SendCommand(resourceHeader, 40);

		InitializeRequest(backingHeader, 48, Commands.ResourceAttachBacking);
		backingHeader.Store32(24, nextResourceId);
		backingHeader.Store32(28, 1);
		backingHeader.Store64(32, frameBufferMemory.ToUInt64());
		backingHeader.Store32(40, frameBufferSize);
		SendCommand(backingHeader, 48);

		resourceId = nextResourceId;
		FrameBuffer = new FrameBuffer32(new ConstrainedPointer(frameBufferMemory, frameBufferSize), width, height, (x, y) => (y * width + x) * 4);
	}

	public bool TryResize()
	{
		var config = virtIODevice.DeviceConfigurationPointer;
		var offset = virtIODevice.DeviceConfigurationOffset;
		// Poll display information even if a frontend's subsequent event notification was lost.
		if ((config.Read32(offset + Configuration.EventsRead) & Configuration.DisplayEvent) != 0)
			config.Write32(offset + Configuration.EventsClear, Configuration.DisplayEvent);
		InitializeRequest(resourceHeader, ControlHeader.Size, Commands.GetDisplayInfo);
		if (virtIODevice.SendRequest(Queues.Control, resourceHeader, ControlHeader.Size) != Commands.ResponseOkDisplayInfo)
			throw new InvalidOperationException("VirtIO GPU display information request failed.");
		var width = virtIODevice.ReadResponse32(32);
		var height = virtIODevice.ReadResponse32(36);
		var enabled = virtIODevice.ReadResponse32(40);
		if (enabled == 0)
			return false;
		if (!VirtIOGPUResizeLimits.Supports(width, height))
		{
			if (!hasRejectedSize || width != rejectedWidth || height != rejectedHeight)
			{
				var message = "VirtIO GPU: unsupported display size " + width + "x" + height;
				HAL.DebugWriteLine(message);
				StatusMessage?.Invoke("Warning: " + message);
			}
			rejectedWidth = width;
			rejectedHeight = height;
			hasRejectedSize = true;
			return false;
		}
		hasRejectedSize = false;
		if (FrameBuffer != null && width == FrameBuffer.Width && height == FrameBuffer.Height)
			return false;

		SetMode(width, height);
		return true;
	}

	public void Disable()
	{ }

	public void Enable()
	{ }

	public void Update(uint x, uint y, uint width, uint height)
	{
		if (FrameBuffer == null)
			throw new InvalidOperationException("VirtIO GPU mode has not been set");

		if (x >= FrameBuffer.Width || y >= FrameBuffer.Height)
			return;

		width = Math.Min(width, FrameBuffer.Width - x);
		height = Math.Min(height, FrameBuffer.Height - y);
		if (width == 0 || height == 0)
			return;

		var previousResourceId = scanoutResourceId;
		var switchScanout = resourceId != scanoutResourceId;
		if (switchScanout)
		{
			// Keep the old scanout visible until the replacement's pixels are on the host.
			x = 0;
			y = 0;
			width = FrameBuffer.Width;
			height = FrameBuffer.Height;
		}

		InitializeRequest(transferHeader, 56, Commands.TransferToHost2D);
		transferHeader.Store32(24, x);
		transferHeader.Store32(28, y);
		transferHeader.Store32(32, width);
		transferHeader.Store32(36, height);
		transferHeader.Store32(48, resourceId);
		SendCommand(transferHeader, 56);

		if (switchScanout)
		{
			InitializeRequest(scanoutHeader, 48, Commands.SetScanout);
			scanoutHeader.Store32(32, width);
			scanoutHeader.Store32(36, height);
			scanoutHeader.Store32(40, 0);
			scanoutHeader.Store32(44, resourceId);
			SendCommand(scanoutHeader, 48);
			scanoutResourceId = resourceId;
		}

		InitializeRequest(flushHeader, 48, Commands.ResourceFlush);
		flushHeader.Store32(24, x);
		flushHeader.Store32(28, y);
		flushHeader.Store32(32, width);
		flushHeader.Store32(36, height);
		flushHeader.Store32(40, resourceId);
		SendCommand(flushHeader, 48);
		if (switchScanout && previousResourceId != 0)
			ReleaseResource(previousResourceId);
	}

	private void ReleaseResource(uint id)
	{
		InitializeRequest(resourceHeader, 32, Commands.ResourceUnref);
		resourceHeader.Store32(24, id);
		SendCommand(resourceHeader, 32);
	}

	public void CopyRectangle(uint x, uint y, uint newX, uint newY, uint width, uint height)
	{
		if (FrameBuffer == null || x >= FrameBuffer.Width || y >= FrameBuffer.Height || newX >= FrameBuffer.Width || newY >= FrameBuffer.Height)
			return;

		width = Math.Min(width, Math.Min(FrameBuffer.Width - x, FrameBuffer.Width - newX));
		height = Math.Min(height, Math.Min(FrameBuffer.Height - y, FrameBuffer.Height - newY));

		var copyRowsBackward = newY > y && newY < y + height;
		var firstRow = copyRowsBackward ? (int)height - 1 : 0;
		var rowEnd = copyRowsBackward ? -1 : (int)height;
		var rowStep = copyRowsBackward ? -1 : 1;
		for (var row = firstRow; row != rowEnd; row += rowStep)
		{
			if (newY == y && newX > x && newX < x + width)
			{
				for (var column = (int)width - 1; column >= 0; column--)
					FrameBuffer.SetPixel(FrameBuffer.GetPixel(x + (uint)column, y + (uint)row), newX + (uint)column, newY + (uint)row);
			}
			else
			{
				for (var column = 0u; column < width; column++)
					FrameBuffer.SetPixel(FrameBuffer.GetPixel(x + column, y + (uint)row), newX + column, newY + (uint)row);
			}
		}
	}

	public bool SupportsHardwareCursor() => false;

	public void DefineCursor(FrameBuffer32 image) => throw new NotSupportedException("VirtIO GPU hardware cursors are not supported");

	public void SetCursor(bool visible, uint x, uint y) => throw new NotSupportedException("VirtIO GPU hardware cursors are not supported");

	private void InitializeRequest(Pointer request, uint size, uint command)
	{
		Internal.MemorySet(request, 0, size);
		request.Store32(ControlHeader.Type, command);
	}

	private void SendCommand(Pointer request, uint requestSize)
	{
		var response = virtIODevice.SendRequest(Queues.Control, request, requestSize);
		if (response != Commands.ResponseOkNoData)
			throw new InvalidOperationException($"VirtIO GPU command failed with response 0x{response:X8}");
	}
}
