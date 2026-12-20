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
public class VirtIOGPU : BaseDeviceDriver, IGraphicsDevice
{
	private static class Features
	{
		public const uint InOrder = 1u << (VirtIOFeatures.InOrder & 31);
		public const uint Version1 = 1u << (VirtIOFeatures.Version1 & 31);
	}

	private static class Configuration
	{
		public const byte NumScanOuts = 8;
	}

	private static class Queues
	{
		public const ushort Control = 0;
	}

	private static class Commands
	{
		public const uint ResourceCreate2D = 0x0101;
		public const uint SetScanout = 0x0103;
		public const uint ResourceFlush = 0x0104;
		public const uint TransferToHost2D = 0x0105;
		public const uint ResourceAttachBacking = 0x0106;
		public const uint ResponseOkNoData = 0x1100;
		public const uint ResourceId = 1;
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

	public FrameBuffer32 FrameBuffer { get; private set; }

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
		var frameBufferMemory = HAL.AllocateDmaMemory(frameBufferSize, 4096).Address;

		InitializeRequest(resourceHeader, 40, Commands.ResourceCreate2D);
		resourceHeader.Store32(24, Commands.ResourceId);
		resourceHeader.Store32(28, Commands.FormatB8G8R8A8Unorm);
		resourceHeader.Store32(32, width);
		resourceHeader.Store32(36, height);
		SendCommand(resourceHeader, 40);

		InitializeRequest(backingHeader, 48, Commands.ResourceAttachBacking);
		backingHeader.Store32(24, Commands.ResourceId);
		backingHeader.Store32(28, 1);
		backingHeader.Store64(32, frameBufferMemory.ToUInt64());
		backingHeader.Store32(40, frameBufferSize);
		SendCommand(backingHeader, 48);

		InitializeRequest(scanoutHeader, 48, Commands.SetScanout);
		scanoutHeader.Store32(32, width);
		scanoutHeader.Store32(36, height);
		scanoutHeader.Store32(40, 0);
		scanoutHeader.Store32(44, Commands.ResourceId);
		SendCommand(scanoutHeader, 48);

		FrameBuffer = new FrameBuffer32(new ConstrainedPointer(frameBufferMemory, frameBufferSize), width, height, (x, y) => (y * width + x) * 4);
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

		InitializeRequest(transferHeader, 56, Commands.TransferToHost2D);
		transferHeader.Store32(24, x);
		transferHeader.Store32(28, y);
		transferHeader.Store32(32, width);
		transferHeader.Store32(36, height);
		transferHeader.Store32(48, Commands.ResourceId);
		SendCommand(transferHeader, 56);

		InitializeRequest(flushHeader, 48, Commands.ResourceFlush);
		flushHeader.Store32(24, x);
		flushHeader.Store32(28, y);
		flushHeader.Store32(32, width);
		flushHeader.Store32(36, height);
		flushHeader.Store32(40, Commands.ResourceId);
		SendCommand(flushHeader, 48);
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
