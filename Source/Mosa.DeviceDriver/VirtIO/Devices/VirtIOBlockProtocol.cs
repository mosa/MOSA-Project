// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>Synchronous read-only VirtIO block protocol using three-descriptor requests.</summary>
public sealed class VirtIOBlockProtocol
{
	public const uint SectorSize = 512;
	public const uint MaximumRequestSectors = 128;
	public const uint RequestHeaderSize = 16;
	public const uint ReadOnlyFeature = 5;
	private const ushort RequestQueueIndex = 0;
	private const uint ReadRequest = 0;

	private readonly VirtIODevice device;
	private readonly IVirtIOInitializationWait wait;
	private readonly IVirtIOMemoryAllocator allocator;
	private readonly IVirtIOMemoryOrdering ordering;
	private readonly uint completionWaitIterations;
	private readonly object sync = new object();
	private VirtIODeviceQueue requestQueue;
	private IVirtIOMemory header;
	private IVirtIOMemory data;
	private IVirtIOMemory status;
	private bool initializationAttempted;
	private bool initialized;
	private bool disposed;

	public VirtIOBlockProtocol(IVirtIOTransport transport, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, uint completionWaitIterations = 1000000)
		: this(new VirtIODevice(transport, wait, new VirtIOBlockFeaturePolicy(), completionWaitIterations), wait, allocator, ordering, completionWaitIterations)
	{ }

	internal VirtIOBlockProtocol(VirtIODevice device, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, uint completionWaitIterations)
	{
		this.device = device ?? throw new ArgumentNullException(nameof(device));
		this.wait = wait ?? throw new ArgumentNullException(nameof(wait));
		this.allocator = allocator ?? throw new ArgumentNullException(nameof(allocator));
		this.ordering = ordering ?? throw new ArgumentNullException(nameof(ordering));
		if (completionWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(completionWaitIterations));
		this.completionWaitIterations = completionWaitIterations;
	}

	public ulong SectorCount { get; private set; }

	public bool DeviceReadOnly { get; private set; }

	public void Initialize()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			if (initialized || device.IsActive || initializationAttempted)
				throw new InvalidOperationException("VirtIO block protocol cannot be initialized twice without replacement");
			initializationAttempted = true;
			try
			{
				device.Reset();
				var features = new VirtIOFeatureSet();
				features.Set(VirtIODevice.Version1Feature);
				features.Set(ReadOnlyFeature);
				device.Initialize(features, current =>
				{
					current.CreateQueue(RequestQueueIndex, allocator, ordering, 4);
					requestQueue = FindQueue(current, RequestQueueIndex);
				});
				DeviceReadOnly = device.NegotiatedFeatures.IsSet(ReadOnlyFeature);
				if (!VirtIOConfiguration.TryReadUInt64(device.Transport, 0, out var capacity) || capacity == 0)
					throw new InvalidOperationException("VirtIO block capacity did not stabilize or is empty");
				header = allocator.Allocate(RequestHeaderSize, 16);
				data = allocator.Allocate(MaximumRequestSectors * SectorSize, 16);
				status = allocator.Allocate(1, 1);
				SectorCount = capacity;
				initialized = true;
			}
			catch
			{
				initialized = false;
				requestQueue = null;
				SectorCount = 0;
				device.Abort();
				throw;
			}
		}
	}

	public bool ReadBlock(ulong block, uint count, byte[] destination)
	{
		if (destination == null)
			throw new ArgumentNullException(nameof(destination));
		lock (sync)
		{
			ThrowIfDisposed();
			EnsureActive();
			if (block > SectorCount || count > SectorCount - block || !HasRequiredBufferLength(count, destination.Length))
				return false;
			if (count == 0)
				return true;
			try
			{
				var completed = 0u;
				while (completed < count)
				{
					var sectors = Math.Min(count - completed, MaximumRequestSectors);
					var bytes = sectors * SectorSize;
					header.Clear();
					header.Write32(0, ReadRequest);
					header.Write32(4, 0);
					header.Write64(8, block + completed);
					status.Write8(0, byte.MaxValue);
					ordering.Synchronize(header, VirtIODmaDirection.ToDevice);
					ordering.Synchronize(status, VirtIODmaDirection.Bidirectional);
					var buffers = new[]
					{
						new VirtIOQueueBuffer(header, 0, RequestHeaderSize, false),
						new VirtIOQueueBuffer(data, 0, bytes, true),
						new VirtIOQueueBuffer(status, 0, 1, true),
					};
					var completion = VirtIORequest.SubmitAndWait(device, requestQueue, buffers, wait, completionWaitIterations);
					if (completion.Length != bytes + 1)
						throw new InvalidOperationException("VirtIO block read returned an incorrect used length");
					if (status.Read8(0) != 0)
						throw new InvalidOperationException("VirtIO block device returned an I/O error");
					var offset = completed * SectorSize;
					for (var index = 0u; index < bytes; index++)
						destination[offset + index] = data.Read8(index);
					completed += sectors;
				}
				return true;
			}
			catch
			{
				device.Abort();
				throw;
			}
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
				error = "VirtIO block device reset was not confirmed; request buffers remain owned";
				return false;
			}
			var success = true;
			success &= TryDisposeMemory(ref header, ref error);
			success &= TryDisposeMemory(ref data, ref error);
			success &= TryDisposeMemory(ref status, ref error);
			if (success)
			{
				disposed = true;
				initialized = false;
				requestQueue = null;
				SectorCount = 0;
			}
			return success;
		}
	}

	private static bool TryDisposeMemory(ref IVirtIOMemory memory, ref string error)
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
			error = error == null ? exception.Message : error + "; " + exception.Message;
			return false;
		}
	}

	private static bool HasRequiredBufferLength(uint count, int bufferLength)
	{
		var bytes = (ulong)count * SectorSize;
		return bufferLength >= 0 && bytes <= int.MaxValue && bytes <= (ulong)bufferLength;
	}

	private static VirtIODeviceQueue FindQueue(VirtIODevice device, ushort index)
	{
		foreach (var queue in device.Queues)
			if (queue.Index == index)
				return queue;
		throw new InvalidOperationException("VirtIO block request queue was not configured");
	}

	private void EnsureActive()
	{
		if (!initialized || !device.IsActive || requestQueue == null || header == null || data == null || status == null)
			throw new InvalidOperationException("VirtIO block protocol is not active");
	}

	private void ThrowIfDisposed()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIOBlockProtocol));
	}
}

public sealed class VirtIOBlockFeaturePolicy : IVirtIOFeaturePolicy
{
	public void Validate(VirtIOFeatureSet requested)
	{
		var allowedLow = 1u << (int)VirtIOBlockProtocol.ReadOnlyFeature;
		if (requested.WordCount != 2 || !requested.IsSet(VirtIODevice.Version1Feature) ||
			(requested.ReadWord(0) & ~allowedLow) != 0 || (requested.ReadWord(1) & ~1u) != 0)
			throw new NotSupportedException("VirtIO block supports only VERSION_1 and optional READ_ONLY");
	}

	public void ValidateNegotiated(VirtIOFeatureSet requested, VirtIOFeatureSet negotiated)
	{
		if (!negotiated.IsSet(VirtIODevice.Version1Feature) || (negotiated.ReadWord(1) & ~1u) != 0 ||
			(negotiated.ReadWord(0) & ~(1u << (int)VirtIOBlockProtocol.ReadOnlyFeature)) != 0)
			throw new InvalidOperationException("VirtIO block feature negotiation failed");
	}
}
