// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Synchronous VirtIO GPU 2D command protocol. Optional GPU features,
/// including the old driver's unsupported IN_ORDER bit, are not negotiated.
/// </summary>
public sealed class VirtIOGPUProtocol : IVirtIOGPUDeviceProtocol
{
	public const uint ControlHeaderSize = 24;
	public const uint ResponseHeaderSize = 24;
	public const uint NumScanoutsOffset = 8;
	public const uint FenceFlag = 1;
	public const uint ResponseOkNoData = 0x1100;
	private const uint ResponseOkDisplayInfo = 0x1101;
	private const uint DisplayInfoSize = 24 + 16 * 24;
	private const ushort ControlQueueIndex = 0;
	private const uint ResourceId = 1;
	private const uint FormatB8G8R8A8UNorm = 1;

	private readonly VirtIODevice device;
	private readonly IVirtIOInitializationWait wait;
	private readonly IVirtIOMemoryAllocator allocator;
	private readonly IVirtIOMemoryOrdering ordering;
	private readonly uint completionWaitIterations;
	private readonly object sync = new object();
	private VirtIODeviceQueue controlQueue;
	private IVirtIOMemory requestMemory;
	private IVirtIOMemory responseMemory;
	private uint resourceWidth;
	private uint resourceHeight;
	private uint resourceBackingSize;
	private bool resourceAttached;
	private uint nextFenceId = 1;
	private bool initializationAttempted;
	private bool initialized;
	private bool disposed;

	public VirtIOGPUProtocol(IVirtIOTransport transport, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, uint completionWaitIterations = 100000)
		: this(new VirtIODevice(transport, wait, new VirtIOGPUFeaturePolicy(), completionWaitIterations), wait, allocator, ordering, completionWaitIterations)
	{ }

	internal VirtIOGPUProtocol(VirtIODevice device, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, uint completionWaitIterations)
	{
		this.device = device ?? throw new ArgumentNullException(nameof(device));
		this.wait = wait ?? throw new ArgumentNullException(nameof(wait));
		this.allocator = allocator ?? throw new ArgumentNullException(nameof(allocator));
		this.ordering = ordering ?? throw new ArgumentNullException(nameof(ordering));
		if (completionWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(completionWaitIterations));
		this.completionWaitIterations = completionWaitIterations;
	}

	public void Initialize()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			if (initialized || device.IsActive)
				throw new InvalidOperationException("VirtIO GPU protocol is already initialized");
			if (initializationAttempted)
				throw new InvalidOperationException("VirtIO GPU protocol cleanup must complete before initialization can be retried");
			initializationAttempted = true;
			try
			{
				device.Reset();
				var features = new VirtIOFeatureSet();
				features.Set(VirtIODevice.Version1Feature);
				device.Initialize(features, current =>
				{
					current.CreateQueue(ControlQueueIndex, allocator, ordering);
					controlQueue = FindQueue(current, ControlQueueIndex);
				});
				if (!VirtIOConfiguration.TryReadUInt32(device.Transport, NumScanoutsOffset, out var scanouts) || scanouts == 0 || scanouts > 16)
					throw new InvalidOperationException("VirtIO GPU reports an invalid scanout count");
				requestMemory = allocator.Allocate(256, 8);
				try
				{
					responseMemory = allocator.Allocate(DisplayInfoSize, 8);
				}
				catch
				{
					requestMemory.Dispose();
					requestMemory = null;
					throw;
				}
				initialized = true;
			}
			catch
			{
				controlQueue = null;
				resourceAttached = false;
				resourceWidth = 0;
				resourceHeight = 0;
				resourceBackingSize = 0;
				device.Abort();
				throw;
			}
		}
	}

	public bool TryGetDisplaySize(out uint width, out uint height)
	{
		lock (sync)
		{
			EnsureActive();
			BeginCommand(0x0100, ControlHeaderSize);
			SendCommand(ControlHeaderSize, DisplayInfoSize, ResponseOkDisplayInfo);
			width = responseMemory.Read32(32);
			height = responseMemory.Read32(36);
			return responseMemory.Read32(40) != 0;
		}
	}

	public void CreateResource(uint width, uint height, ulong backingAddress, uint backingSize)
	{
		lock (sync)
		{
			EnsureActive();
			if (resourceAttached)
				throw new InvalidOperationException("Destroy the current VirtIO GPU resource before creating another");
			if (width == 0 || height == 0 || backingAddress == 0 || backingSize == 0)
				throw new ArgumentOutOfRangeException(nameof(width));
			var expectedSize = CheckedFramebufferSize(width, height);
			if (backingSize != expectedSize)
				throw new ArgumentException("GPU backing store must exactly match the resource extent", nameof(backingSize));
			if (backingAddress > ulong.MaxValue - (backingSize - 1))
				throw new ArgumentOutOfRangeException(nameof(backingAddress), "GPU backing address range overflows");

			BeginCommand(0x0101, 40);
			requestMemory.Write32(24, ResourceId);
			requestMemory.Write32(28, FormatB8G8R8A8UNorm);
			requestMemory.Write32(32, width);
			requestMemory.Write32(36, height);
			SendCommand(40);

			BeginCommand(0x0106, 48);
			requestMemory.Write32(24, ResourceId);
			requestMemory.Write32(28, 1);
			requestMemory.Write64(32, backingAddress);
			requestMemory.Write32(40, expectedSize);
			requestMemory.Write32(44, 0);
			SendCommand(48);

			BeginCommand(0x0103, 48);
			WriteRectangle(24, 0, 0, width, height);
			requestMemory.Write32(40, 0);
			requestMemory.Write32(44, ResourceId);
			SendCommand(48);
			resourceWidth = width;
			resourceHeight = height;
			resourceBackingSize = expectedSize;
			resourceAttached = true;
		}
	}

	public void Update(uint x, uint y, uint width, uint height, uint framebufferWidth, uint framebufferHeight)
	{
		lock (sync)
		{
			EnsureActive();
			EnsureResourceAttached();
			if (framebufferWidth != resourceWidth || framebufferHeight != resourceHeight)
				throw new ArgumentException("VirtIO GPU update dimensions must match the attached resource", nameof(framebufferWidth));
			var framebufferSize = resourceBackingSize;
			if (width == 0 || height == 0)
				throw new ArgumentOutOfRangeException(nameof(width), "VirtIO GPU update rectangle is empty");
			if (x >= framebufferWidth || y >= framebufferHeight || width > framebufferWidth - x || height > framebufferHeight - y)
				throw new ArgumentOutOfRangeException(nameof(x), "VirtIO GPU update rectangle exceeds the framebuffer");
			var offset = ((ulong)y * framebufferWidth + x) * 4;
			if (offset > framebufferSize - 4)
				throw new ArgumentOutOfRangeException(nameof(y), "VirtIO GPU update offset exceeds the framebuffer");

			BeginCommand(0x0105, 56);
			WriteRectangle(24, x, y, width, height);
			requestMemory.Write64(40, offset);
			requestMemory.Write32(48, ResourceId);
			requestMemory.Write32(52, 0);
			SendCommand(56);

			BeginCommand(0x0104, 48);
			WriteRectangle(24, x, y, width, height);
			requestMemory.Write32(40, ResourceId);
			requestMemory.Write32(44, 0);
			SendCommand(48);
		}
	}

	public void DisableScanout()
	{
		lock (sync)
		{
			EnsureActive();
			EnsureResourceAttached();
			BeginCommand(0x0103, 48);
			WriteRectangle(24, 0, 0, 0, 0);
			requestMemory.Write32(40, 0);
			requestMemory.Write32(44, 0);
			SendCommand(48);
		}
	}

	public bool IsResourceDestroyed
	{
		get { lock (sync) return !resourceAttached; }
	}

	public void DestroyResource()
	{
		lock (sync)
		{
			EnsureActive();
			EnsureResourceAttached();
			BeginCommand(0x0107, 32);
			requestMemory.Write32(24, ResourceId);
			requestMemory.Write32(28, 0);
			SendCommand(32);

			BeginCommand(0x0102, 32);
			requestMemory.Write32(24, ResourceId);
			requestMemory.Write32(28, 0);
			SendCommand(32);
			resourceAttached = false;
			resourceWidth = 0;
			resourceHeight = 0;
			resourceBackingSize = 0;
		}
	}

	public bool TryDispose(out string error)
	{
		lock (sync)
		{
			error = null;
			if (disposed)
				return true;
			try
			{
				device.Dispose();
			}
			catch (Exception exception)
			{
				error = exception.Message;
				return false;
			}
			if (!device.IsDisposalComplete)
			{
				error = "VirtIO GPU device/queue disposal was not confirmed; command buffers remain owned";
				return false;
			}

			var success = true;
			success &= TryDisposeMemory(ref requestMemory, "request", ref error);
			success &= TryDisposeMemory(ref responseMemory, "response", ref error);
			if (success)
			{
				disposed = true;
				initialized = false;
				resourceAttached = false;
			}
			return success;
		}
	}

	private static bool TryDisposeMemory(ref IVirtIOMemory memory, string name, ref string error)
	{
		if (memory == null)
			return true;
		try
		{
			memory.Dispose();
			memory = null;
			return true;
		}
		catch (Exception exception)
		{
			error = error == null ? name + " buffer disposal failed: " + exception.Message : error + "; " + name + " buffer disposal failed: " + exception.Message;
			return false;
		}
	}

	private void BeginCommand(uint type, uint requestSize)
	{
		if (requestSize < ControlHeaderSize || requestSize > requestMemory.Size)
			throw new ArgumentOutOfRangeException(nameof(requestSize));
		requestMemory.Clear();
		responseMemory.Clear();
		var fenceId = nextFenceId++;
		if (nextFenceId == 0)
			nextFenceId = 1;
		requestMemory.Write32(0, type);
		requestMemory.Write32(4, FenceFlag);
		requestMemory.Write64(8, fenceId);
		ordering.Synchronize(requestMemory, VirtIODmaDirection.ToDevice);
	}

	private void SendCommand(uint requestSize, uint responseSize = ResponseHeaderSize, uint responseType = ResponseOkNoData)
	{
		var buffers = new[]
		{
			new VirtIOQueueBuffer(requestMemory, 0, requestSize, false),
			new VirtIOQueueBuffer(responseMemory, 0, responseSize, true)
		};
		try
		{
			var completion = VirtIORequest.SubmitAndWait(device, controlQueue, buffers, wait, completionWaitIterations);
			if (completion.Length != responseSize)
				throw new InvalidOperationException("VirtIO GPU response has an invalid length");
			if (responseMemory.Read32(0) != responseType)
				throw new InvalidOperationException("VirtIO GPU command returned an error response");
			if ((responseMemory.Read32(4) & FenceFlag) == 0 || responseMemory.Read64(8) != requestMemory.Read64(8))
				throw new InvalidOperationException("VirtIO GPU response fence does not match the request");
		}
		catch
		{
			device.Abort();
			throw;
		}
	}

	private void WriteRectangle(uint offset, uint x, uint y, uint width, uint height)
	{
		requestMemory.Write32(offset, x);
		requestMemory.Write32(offset + 4, y);
		requestMemory.Write32(offset + 8, width);
		requestMemory.Write32(offset + 12, height);
	}

	private static uint CheckedFramebufferSize(uint width, uint height)
	{
		if (width == 0 || height == 0)
			throw new ArgumentOutOfRangeException(nameof(width), "Invalid VirtIO GPU framebuffer dimensions");
		var pixels = (ulong)width * height;
		if (pixels > uint.MaxValue / 4u)
			throw new ArgumentOutOfRangeException(nameof(width), "Invalid VirtIO GPU framebuffer dimensions");
		return (uint)pixels * 4u;
	}

	private static VirtIODeviceQueue FindQueue(VirtIODevice device, ushort index)
	{
		foreach (var queue in device.Queues)
			if (queue.Index == index)
				return queue;
		return null;
	}

	private void EnsureActive()
	{
		if (!initialized || !device.IsActive || controlQueue == null || requestMemory == null || responseMemory == null)
			throw new InvalidOperationException("VirtIO GPU protocol is not active");
	}

	private void EnsureResourceAttached()
	{
		if (!resourceAttached)
			throw new InvalidOperationException("VirtIO GPU resource has not been created");
	}

	private void ThrowIfDisposed()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIOGPUProtocol));
	}
}

/// <summary>
/// GPU feature policy for the synchronous 2D implementation.
/// </summary>
public sealed class VirtIOGPUFeaturePolicy : IVirtIOFeaturePolicy
{
	public void Validate(VirtIOFeatureSet requested)
	{
		if (requested == null)
			throw new ArgumentNullException(nameof(requested));
		ValidateBits(requested);
	}

	public void ValidateNegotiated(VirtIOFeatureSet requested, VirtIOFeatureSet negotiated) => ValidateBits(negotiated);

	private static void ValidateBits(VirtIOFeatureSet features)
	{
		for (var word = 0u; word < features.WordCount; word++)
		{
			var supported = word == 0 ? 1u << (int)VirtIODevice.EventIndexFeature : 1u << (int)(VirtIODevice.Version1Feature - 32);
			if ((features.ReadWord(word) & ~supported) != 0)
				throw new NotSupportedException("Unsupported VirtIO GPU feature requested");
		}
	}
}
