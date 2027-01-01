// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// A modern split virtqueue with fixed per-head metadata for multiple outstanding chains.
/// </summary>
public sealed class VirtIOQueue : IDisposable
{
	public const ushort DescriptorNext = 1;
	public const ushort DescriptorWrite = 2;
	public const ulong MaximumChainBytes = 1ul << 32;

	private readonly IVirtIOMemory descriptorMemory;
	private readonly IVirtIOMemory availableMemory;
	private readonly IVirtIOMemory usedMemory;
	private readonly IVirtIOMemoryOrdering ordering;
	private readonly bool ownsMemory;
	private readonly ushort[] freeDescriptors;
	private readonly object sync = new object();
	private int freeCount;
	private ushort availableIndex;
	private ushort lastUsedIndex;
	private uint nextToken = 1;
	private readonly uint[] outstandingTokens;
	private readonly ushort[][] outstandingDescriptors;
	private readonly VirtIOQueueBuffer[][] outstandingBuffers;
	private readonly ulong[] writableCapacities;
	private readonly bool[] completionBatchHeads;
	private int outstandingCount;
	private int completionBatchRemaining;
	private bool failed;
	private bool resetRequired;
	private bool quiesced = true;
	private bool accepting;
	private bool disposePending;
	private bool disposed;
	private bool eventIndexEnabled;
	private bool interruptsSuppressed = true;
	private bool deviceConfigured;
	private bool resetConfirmed = true;
	private bool cleanupFailed;
	private bool descriptorsDisposed;
	private bool availableDisposed;
	private bool usedDisposed;

	public VirtIOQueue(ushort size, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering)
	{
		if (allocator == null)
			throw new ArgumentNullException(nameof(allocator));
		if (ordering == null)
			throw new ArgumentNullException(nameof(ordering));
		if (!VirtIOQueueLayout.IsValidSize(size))
			throw new ArgumentOutOfRangeException(nameof(size));

		Size = size;
		this.ordering = ordering;
		ownsMemory = true;
		outstandingTokens = new uint[size];
		completionBatchHeads = new bool[size];
		outstandingDescriptors = new ushort[size][];
		outstandingBuffers = new VirtIOQueueBuffer[size][];
		writableCapacities = new ulong[size];
		IVirtIOMemory descriptors = null;
		IVirtIOMemory available = null;
		IVirtIOMemory used = null;
		var initialized = false;
		try
		{
			descriptors = allocator.Allocate(VirtIOQueueLayout.DescriptorSize(size), VirtIOQueueLayout.DescriptorAlignment);
			available = allocator.Allocate(VirtIOQueueLayout.AvailableSize(size), VirtIOQueueLayout.AvailableAlignment);
			used = allocator.Allocate(VirtIOQueueLayout.UsedSize(size), VirtIOQueueLayout.UsedAlignment);
			ValidateRegion(descriptors, VirtIOQueueLayout.DescriptorSize(size), VirtIOQueueLayout.DescriptorAlignment, nameof(descriptors));
			ValidateRegion(available, VirtIOQueueLayout.AvailableSize(size), VirtIOQueueLayout.AvailableAlignment, nameof(available));
			ValidateRegion(used, VirtIOQueueLayout.UsedSize(size), VirtIOQueueLayout.UsedAlignment, nameof(used));
			descriptorMemory = descriptors;
			availableMemory = available;
			usedMemory = used;
			freeDescriptors = CreateFreeDescriptors(size, out freeCount);
			InitializeRings();
			PublishInterruptState();
			initialized = true;
		}
		finally
		{
			if (!initialized)
				DisposeRegions(descriptors, available, used, true);
		}
	}

	/// <summary>
	/// Initializes a queue over caller-owned memory. The caller retains ownership of the memory.
	/// </summary>
	public VirtIOQueue(ushort size, IVirtIOMemory descriptorMemory, IVirtIOMemory availableMemory, IVirtIOMemory usedMemory, IVirtIOMemoryOrdering ordering)
	{
		if (!VirtIOQueueLayout.IsValidSize(size))
			throw new ArgumentOutOfRangeException(nameof(size));
		if (ordering == null)
			throw new ArgumentNullException(nameof(ordering));
		ValidateRegion(descriptorMemory, VirtIOQueueLayout.DescriptorSize(size), VirtIOQueueLayout.DescriptorAlignment, nameof(descriptorMemory));
		ValidateRegion(availableMemory, VirtIOQueueLayout.AvailableSize(size), VirtIOQueueLayout.AvailableAlignment, nameof(availableMemory));
		ValidateRegion(usedMemory, VirtIOQueueLayout.UsedSize(size), VirtIOQueueLayout.UsedAlignment, nameof(usedMemory));

		Size = size;
		this.descriptorMemory = descriptorMemory;
		this.availableMemory = availableMemory;
		this.usedMemory = usedMemory;
		this.ordering = ordering;
		outstandingTokens = new uint[size];
		completionBatchHeads = new bool[size];
		outstandingDescriptors = new ushort[size][];
		outstandingBuffers = new VirtIOQueueBuffer[size][];
		writableCapacities = new ulong[size];
		freeDescriptors = CreateFreeDescriptors(size, out freeCount);
		InitializeRings();
		PublishInterruptState();
	}

	public ushort Size { get; }

	public VirtIOQueueAddresses Addresses => new VirtIOQueueAddresses(descriptorMemory.DeviceAddress, availableMemory.DeviceAddress, usedMemory.DeviceAddress);

	public ushort AvailableIndex
	{
		get { lock (sync) return availableIndex; }
	}

	public ushort LastUsedIndex
	{
		get { lock (sync) return lastUsedIndex; }
	}

	public int FreeDescriptorCount
	{
		get { lock (sync) return freeCount; }
	}

	public int OutstandingCount
	{
		get { lock (sync) return outstandingCount; }
	}

	public bool IsFailed
	{
		get { lock (sync) return failed; }
	}

	public bool IsDisposed
	{
		get { lock (sync) return disposed; }
	}

	/// <summary>
	/// Marks the queue as potentially visible to the device before transport configuration.
	/// </summary>
	internal void MarkConfigured()
	{
		lock (sync)
		{
			if (disposed)
				throw new ObjectDisposedException(nameof(VirtIOQueue));
			if (failed || resetRequired)
				throw new InvalidOperationException("Virtqueue requires a device reset before configuration");
			if (accepting && !quiesced)
				throw new InvalidOperationException("Virtqueue cannot be reconfigured while active");
			deviceConfigured = true;
			resetConfirmed = false;
			accepting = false;
			quiesced = true;
		}
	}

	/// <summary>
	/// Marks the queue active after the transport configured it and set DRIVER_OK.
	/// </summary>
	internal void MarkActive()
	{
		lock (sync)
		{
			if (disposed)
				throw new ObjectDisposedException(nameof(VirtIOQueue));
			if (failed || resetRequired)
				throw new InvalidOperationException("Virtqueue requires a device reset before activation");
			deviceConfigured = true;
			resetConfirmed = false;
			quiesced = false;
			accepting = true;
		}
	}

	/// <summary>
	/// Stops new work without reclaiming memory. Reset must be confirmed by the transport first.
	/// </summary>
	internal void MarkQuiesced()
	{
		lock (sync)
		{
			if (disposed)
				return;
			accepting = false;
			quiesced = true;
		}
	}

	public bool TrySubmit(VirtIOQueueBuffer[] buffers, out uint token) => TrySubmit(buffers, out token, out _);

	public bool TrySubmit(VirtIOQueueBuffer[] buffers, out uint token, out ushort descriptorHead)
	{
		if (buffers == null)
			throw new ArgumentNullException(nameof(buffers));

		lock (sync)
		{
			if (disposePending || cleanupFailed)
				throw new ObjectDisposedException(nameof(VirtIOQueue));
			ThrowIfUnavailable();
			token = 0;
			descriptorHead = 0;
			if (buffers.Length > freeCount)
				return false;

			var request = ValidateRequest(buffers);
			var descriptors = new ushort[request.Length];
			for (var index = 0; index < request.Length; index++)
				descriptors[index] = freeDescriptors[freeCount - 1 - index];

			var candidateToken = nextToken++;
			if (nextToken == 0)
				nextToken = 1;
			if (candidateToken == 0)
				candidateToken = nextToken++;

			// Reserve and record everything before making the request device-visible.
			var head = descriptors[0];
			if (outstandingTokens[head] != 0)
				throw new InvalidOperationException("Virtqueue descriptor metadata is inconsistent");
			freeCount -= request.Length;
			outstandingTokens[head] = candidateToken;
			outstandingDescriptors[head] = descriptors;
			outstandingBuffers[head] = request;
			writableCapacities[head] = GetWritableCapacity(request);
			outstandingCount++;
			var published = false;
			try
			{
				for (var index = 0; index < request.Length; index++)
					WriteDescriptor(descriptors, request, index);

				ordering.Synchronize(descriptorMemory, VirtIODmaDirection.ToDevice);
				ordering.Synchronize(availableMemory, VirtIODmaDirection.ToDevice);
				var ringOffset = (uint)(availableIndex % Size) * 2u;
				availableMemory.Write16(4 + ringOffset, descriptors[0]);
				ordering.Release();
				ordering.Synchronize(availableMemory, VirtIODmaDirection.ToDevice);
				// Once this write is attempted, the device may own the chain even if
				// the accessor throws during post-write validation.
				published = true;
				availableMemory.Write16(2, (ushort)(availableIndex + 1));
				availableIndex++;
				ordering.Release();
				ordering.Synchronize(availableMemory, VirtIODmaDirection.ToDevice);
				token = candidateToken;
				descriptorHead = head;
				return true;
			}
			catch
			{
				failed = true;
				resetRequired = true;
				if (!published)
					RollbackSubmission(head);
				throw;
			}
		}
	}

	public bool TryComplete(out VirtIOQueueCompletion completion)
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			completion = default;
			try
			{
				if (outstandingCount == 0)
					return false;

				ordering.Synchronize(usedMemory, VirtIODmaDirection.FromDevice);
				var currentUsedIndex = usedMemory.Read16(2);
				var advance = (ushort)(currentUsedIndex - lastUsedIndex);
				if (advance == 0)
					return false;
				if (advance > outstandingCount)
					throw Quarantine("Device advanced the used ring beyond the outstanding request count");

				ordering.Acquire();
				ordering.Synchronize(usedMemory, VirtIODmaDirection.FromDevice);
				if (completionBatchRemaining == 0)
				{
					// Track heads in this observed batch even if software resubmits a
					// completed head before a later entry is read.
					Array.Clear(completionBatchHeads, 0, completionBatchHeads.Length);
					completionBatchRemaining = advance;
				}

				var ringOffset = (uint)(lastUsedIndex % Size) * 8u;
				var headValue = usedMemory.Read32(4 + ringOffset);
				var length = usedMemory.Read32(8 + ringOffset);
				if (headValue >= Size)
					throw Quarantine("Device returned an out-of-range descriptor head");
				var head = (ushort)headValue;
				if (completionBatchHeads[head])
					throw Quarantine("Device returned a duplicate descriptor head in one used batch");
				var token = outstandingTokens[head];
				if (token == 0)
					throw Quarantine("Device returned an unexpected descriptor head");
				if (length > writableCapacities[head])
					throw Quarantine("Device returned a used length larger than the writable buffers");

				foreach (var buffer in outstandingBuffers[head])
					if (buffer.DeviceWritable)
						ordering.Synchronize(buffer.Memory, VirtIODmaDirection.FromDevice);

				if (eventIndexEnabled && !interruptsSuppressed)
				{
					WriteUsedEvent((ushort)(lastUsedIndex + 1));
					ordering.Release();
					ordering.Synchronize(availableMemory, VirtIODmaDirection.ToDevice);
				}

				// All validation and synchronization succeeded; commit ownership exactly once.
				var descriptors = outstandingDescriptors[head];
				for (var index = 0; index < descriptors.Length; index++)
					freeDescriptors[freeCount++] = descriptors[index];
				lastUsedIndex++;
				completionBatchRemaining--;
				completionBatchHeads[head] = true;
				completion = new VirtIOQueueCompletion(token, length, head);
				ClearOutstanding(head);
				return true;
			}
			catch
			{
				failed = true;
				resetRequired = true;
				throw;
			}
		}
	}

	public void SuppressInterrupts()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			interruptsSuppressed = true;
			PublishInterruptState();
		}
	}

	public void EnableInterrupts()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			interruptsSuppressed = false;
			PublishInterruptState();
		}
	}

	private void PublishInterruptState()
	{
		if (eventIndexEnabled)
		{
			availableMemory.Write16(0, 0);
			// A notification is due when the device writes the entry named by
			// used_event. Suppression names the previous entry; enablement names
			// the next entry to be completed.
			WriteUsedEvent(interruptsSuppressed ? (ushort)(lastUsedIndex - 1) : lastUsedIndex);
		}
		else
		{
			availableMemory.Write16(0, interruptsSuppressed ? (ushort)1 : (ushort)0);
		}
		ordering.Release();
		ordering.Synchronize(availableMemory, VirtIODmaDirection.ToDevice);
	}

	private void WriteUsedEvent(ushort value) => availableMemory.Write16(VirtIOQueueLayout.AvailableEventOffset(Size), value);

	internal void SetEventIndexEnabled(bool enabled)
	{
		lock (sync)
		{
			if (disposed)
				throw new ObjectDisposedException(nameof(VirtIOQueue));
			if (accepting && !quiesced)
				throw new InvalidOperationException("Queue features cannot change while active");
			eventIndexEnabled = enabled;
			if (!accepting || quiesced)
				PublishInterruptState();
		}
	}

	/// <summary>
	/// Marks software state reset after the transport has confirmed reset and quiesced the device.
	/// This method is device-owned; callers must not use it as a substitute for transport reset.
	/// </summary>
	internal void Reset()
	{
		lock (sync)
		{
			if (disposed)
				return;

			// The transport has confirmed that DMA stopped. Even if software ring
			// reinitialization fails, the memory is no longer device-accessible.
			resetConfirmed = true;
			deviceConfigured = false;
			accepting = false;
			quiesced = true;
			if (disposePending || cleanupFailed)
			{
				try
				{
					DisposeMemory();
					cleanupFailed = false;
				}
				catch
				{
					cleanupFailed = true;
					failed = true;
					resetRequired = true;
					throw;
				}
				return;
			}

			try
			{
				ClearAllOutstanding();
				freeCount = Size;
				for (var index = 0; index < Size; index++)
					freeDescriptors[index] = (ushort)(Size - 1 - index);
				availableIndex = 0;
				lastUsedIndex = 0;
				eventIndexEnabled = false;
				interruptsSuppressed = true;
				InitializeRings();
				PublishInterruptState();
				failed = false;
				resetRequired = false;
			}
			catch
			{
				failed = true;
				resetRequired = true;
				throw;
			}
		}
	}

	private VirtIOQueueBuffer[] ValidateRequest(VirtIOQueueBuffer[] buffers)
	{
		if (buffers.Length == 0 || buffers.Length > Size)
			throw new ArgumentException("Invalid descriptor chain length", nameof(buffers));

		var copy = new VirtIOQueueBuffer[buffers.Length];
		var seenDeviceWritable = false;
		ulong chainBytes = 0;
		for (var index = 0; index < buffers.Length; index++)
		{
			var buffer = buffers[index];
			if (buffer == null)
				throw new ArgumentException("Descriptor buffer cannot be null", nameof(buffers));
			if (buffer.DeviceWritable)
				seenDeviceWritable = true;
			else if (seenDeviceWritable)
				throw new ArgumentException("Device-writable descriptors must follow device-readable descriptors", nameof(buffers));
			chainBytes += buffer.Length;
			if (chainBytes > MaximumChainBytes)
				throw new ArgumentException("Descriptor chain exceeds the 32-bit length limit", nameof(buffers));
			copy[index] = new VirtIOQueueBuffer(buffer.Memory, buffer.Offset, buffer.Length, buffer.DeviceWritable);
		}
		return copy;
	}

	private void WriteDescriptor(ushort[] descriptors, VirtIOQueueBuffer[] buffers, int index)
	{
		var buffer = buffers[index];
		var offset = (uint)descriptors[index] * 16u;
		// Writable payloads can contain dirty CPU cache lines. Clean and invalidate
		// them before publication so a later CPU writeback cannot overwrite device data.
		ordering.Synchronize(buffer.Memory, buffer.DeviceWritable ? VirtIODmaDirection.Bidirectional : VirtIODmaDirection.ToDevice);
		descriptorMemory.Write64(offset, buffer.Memory.DeviceAddress + buffer.Offset);
		descriptorMemory.Write32(offset + 8, buffer.Length);
		var flags = buffer.DeviceWritable ? DescriptorWrite : (ushort)0;
		if (index + 1 < buffers.Length)
			flags |= DescriptorNext;
		descriptorMemory.Write16(offset + 12, flags);
		descriptorMemory.Write16(offset + 14, index + 1 < buffers.Length ? descriptors[index + 1] : (ushort)0);
	}

	private void RollbackSubmission(ushort head)
	{
		var descriptors = outstandingDescriptors[head];
		for (var index = 0; index < descriptors.Length; index++)
			freeDescriptors[freeCount + index] = descriptors[descriptors.Length - 1 - index];
		freeCount += descriptors.Length;
		ClearOutstanding(head);
	}

	private void ClearOutstanding(ushort head)
	{
		outstandingTokens[head] = 0;
		outstandingDescriptors[head] = null;
		outstandingBuffers[head] = null;
		writableCapacities[head] = 0;
		outstandingCount--;
	}

	private void ClearAllOutstanding()
	{
		for (var index = 0; index < Size; index++)
		{
			outstandingTokens[index] = 0;
			outstandingDescriptors[index] = null;
			outstandingBuffers[index] = null;
			writableCapacities[index] = 0;
			completionBatchHeads[index] = false;
		}
		outstandingCount = 0;
		completionBatchRemaining = 0;
	}

	private static ulong GetWritableCapacity(VirtIOQueueBuffer[] buffers)
	{
		ulong capacity = 0;
		foreach (var buffer in buffers)
			if (buffer.DeviceWritable)
				capacity += buffer.Length;
		return capacity;
	}

	private InvalidOperationException Quarantine(string message)
	{
		failed = true;
		resetRequired = true;
		return new InvalidOperationException(message);
	}

	private void InitializeRings()
	{
		descriptorMemory.Clear();
		availableMemory.Clear();
		usedMemory.Clear();
		ordering.Synchronize(descriptorMemory, VirtIODmaDirection.ToDevice);
		ordering.Synchronize(availableMemory, VirtIODmaDirection.ToDevice);
		ordering.Synchronize(usedMemory, VirtIODmaDirection.FromDevice);
		ordering.Release();
	}

	private void ThrowIfUnavailable()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIOQueue));
		if (failed || resetRequired)
			throw new InvalidOperationException("Virtqueue requires a device reset before further use");
		if (!accepting || quiesced)
			throw new InvalidOperationException("Virtqueue is not active");
	}

	private static ushort[] CreateFreeDescriptors(ushort size, out int count)
	{
		var descriptors = new ushort[size];
		for (var index = 0; index < size; index++)
			descriptors[index] = (ushort)(size - 1 - index);
		count = size;
		return descriptors;
	}

	private static void ValidateRegion(IVirtIOMemory memory, uint minimumSize, uint alignment, string name)
	{
		if (memory == null)
			throw new ArgumentNullException(name);
		if (memory.Size < minimumSize)
			throw new ArgumentException("Virtqueue memory region is too small", name);
		if (memory.Alignment < alignment || (memory.DeviceAddress & (alignment - 1)) != 0)
			throw new ArgumentException("Virtqueue memory address is not correctly aligned", name);
		if (memory.DeviceAddress > ulong.MaxValue - (minimumSize - 1))
			throw new ArgumentOutOfRangeException(name, "Virtqueue device address range overflows");
	}

	public void Dispose()
	{
		lock (sync)
		{
			if (disposed)
				return;
			accepting = false;
			quiesced = true;
			if (cleanupFailed || (disposePending && resetConfirmed))
			{
				try
				{
					DisposeMemory();
					cleanupFailed = false;
				}
				catch
				{
					cleanupFailed = true;
					throw;
				}
				return;
			}
			if (outstandingCount != 0 || !resetConfirmed || (deviceConfigured && (failed || resetRequired)))
			{
				disposePending = true;
				return;
			}

			try
			{
				DisposeMemory();
			}
			catch
			{
				cleanupFailed = true;
				throw;
			}
		}
	}

	private void DisposeMemory()
	{
		if (!ownsMemory)
		{
			disposed = true;
			return;
		}

		DisposeRegions(descriptorMemory, availableMemory, usedMemory, false);
		disposed = true;
		disposePending = false;
	}

	private void DisposeRegions(IVirtIOMemory descriptors, IVirtIOMemory available, IVirtIOMemory used, bool constructionFailure)
	{
		Exception firstError = null;
		if (constructionFailure || !descriptorsDisposed)
		{
			try
			{
				descriptors?.Dispose();
				descriptorsDisposed = true;
			}
			catch (Exception exception)
			{
				firstError = exception;
			}
		}
		if (constructionFailure || !availableDisposed)
		{
			try
			{
				available?.Dispose();
				availableDisposed = true;
			}
			catch (Exception exception)
			{
				if (firstError == null)
					firstError = exception;
			}
		}
		if (constructionFailure || !usedDisposed)
		{
			try
			{
				used?.Dispose();
				usedDisposed = true;
			}
			catch (Exception exception)
			{
				if (firstError == null)
					firstError = exception;
			}
		}
		if (firstError != null)
			throw firstError;
	}
}

public sealed class VirtIOQueueBuffer
{
	public IVirtIOMemory Memory { get; }

	public uint Offset { get; }

	public uint Length { get; }

	public bool DeviceWritable { get; }

	public VirtIOQueueBuffer(IVirtIOMemory memory, uint offset, uint length, bool deviceWritable)
	{
		Memory = memory ?? throw new ArgumentNullException(nameof(memory));
		if (offset > memory.Size || length > memory.Size - offset)
			throw new ArgumentOutOfRangeException(nameof(length));
		if (memory.DeviceAddress > ulong.MaxValue - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		if (length != 0 && memory.DeviceAddress + offset > ulong.MaxValue - (length - 1))
			throw new ArgumentOutOfRangeException(nameof(offset));

		Offset = offset;
		Length = length;
		DeviceWritable = deviceWritable;
	}
}

public readonly struct VirtIOQueueCompletion
{
	public uint Token { get; }

	public uint Length { get; }

	public ushort DescriptorHead { get; }

	public VirtIOQueueCompletion(uint token, uint length)
		: this(token, length, 0)
	{ }

	public VirtIOQueueCompletion(uint token, uint length, ushort descriptorHead)
	{
		Token = token;
		Length = length;
		DescriptorHead = descriptorHead;
	}
}
