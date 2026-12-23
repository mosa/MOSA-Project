// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Transport-neutral VirtIO network protocol with no offload features.
/// TX is synchronous; RX uses one owned buffer at a time.
/// </summary>
public sealed class VirtIONetProtocol : IVirtIONetDeviceProtocol
{
	public const uint MacFeature = 5;
	public const uint HeaderSize = 12;
	public const uint MaximumPacketSize = 1514;
	public const uint ReceiveBufferSize = HeaderSize + MaximumPacketSize;
	private const ushort ReceiveQueueIndex = 0;
	private const ushort TransmitQueueIndex = 1;

	private readonly VirtIODevice device;
	private readonly IVirtIOInitializationWait wait;
	private readonly IVirtIOMemoryAllocator allocator;
	private readonly IVirtIOMemoryOrdering ordering;
	private readonly uint completionWaitIterations;
	private readonly object sync = new object();
	private VirtIODeviceQueue receiveQueue;
	private VirtIODeviceQueue transmitQueue;
	private IVirtIOMemory receiveMemory;
	private IVirtIOMemory transmitMemory;
	private bool receivePending;
	private bool initializationAttempted;
	private bool initialized;
	private bool disposed;
	private byte[] macAddress;

	public VirtIONetProtocol(IVirtIOTransport transport, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, uint completionWaitIterations = 100000)
		: this(new VirtIODevice(transport, wait, new VirtIONetFeaturePolicy(), completionWaitIterations), wait, allocator, ordering, completionWaitIterations)
	{ }

	internal VirtIONetProtocol(VirtIODevice device, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, uint completionWaitIterations)
	{
		this.device = device ?? throw new ArgumentNullException(nameof(device));
		this.wait = wait ?? throw new ArgumentNullException(nameof(wait));
		this.allocator = allocator ?? throw new ArgumentNullException(nameof(allocator));
		this.ordering = ordering ?? throw new ArgumentNullException(nameof(ordering));
		if (completionWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(completionWaitIterations));
		this.completionWaitIterations = completionWaitIterations;
	}

	public byte[] MACAddress
	{
		get
		{
			lock (sync)
			{
				if (macAddress == null)
					return null;
				var copy = new byte[macAddress.Length];
				Array.Copy(macAddress, 0, copy, 0, macAddress.Length);
				return copy;
			}
		}
	}

	public void Initialize()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			if (initialized || device.IsActive)
				throw new InvalidOperationException("VirtIO network protocol is already initialized");
			if (initializationAttempted)
				throw new InvalidOperationException("VirtIO network protocol cleanup must complete before initialization can be retried");
			initializationAttempted = true;
			try
			{
				device.Reset();
				var features = new VirtIOFeatureSet();
				features.Set(VirtIODevice.Version1Feature);
				features.Set(MacFeature);
				device.Initialize(features, current =>
				{
					current.CreateQueue(ReceiveQueueIndex, allocator, ordering);
					current.CreateQueue(TransmitQueueIndex, allocator, ordering);
					receiveQueue = FindQueue(current, ReceiveQueueIndex);
					transmitQueue = FindQueue(current, TransmitQueueIndex);
				});
				var negotiatedMac = new byte[6];
				if (!VirtIOConfiguration.TryReadBytes(device.Transport, 0, negotiatedMac))
					throw new InvalidOperationException("VirtIO network MAC configuration did not stabilize");
				receiveMemory = allocator.Allocate(ReceiveBufferSize, 16);
				try
				{
					transmitMemory = allocator.Allocate(ReceiveBufferSize, 16);
				}
				catch
				{
					receiveMemory.Dispose();
					receiveMemory = null;
					throw;
				}
				macAddress = negotiatedMac;
				initialized = true;
				PostReceiveBuffer();
			}
			catch
			{
				receiveQueue = null;
				transmitQueue = null;
				macAddress = null;
				initialized = false;
				device.Abort();
				throw;
			}
		}
	}

	public bool SendPacket(byte[] packet, uint offset, uint length)
	{
		if (packet == null)
			throw new ArgumentNullException(nameof(packet));
		lock (sync)
		{
			ThrowIfDisposed();
			EnsureActive();
			if (length == 0 || length > MaximumPacketSize || offset > (uint)packet.Length || length > (uint)packet.Length - offset)
				return false;
			transmitMemory.Clear();
			transmitMemory.Write16(10, 0); // num_buffers is unused and zero on TX.
			for (var index = 0u; index < length; index++)
				transmitMemory.Write8(HeaderSize + index, packet[offset + index]);
			ordering.Synchronize(transmitMemory, VirtIODmaDirection.ToDevice);
			var buffers = new[] { new VirtIOQueueBuffer(transmitMemory, 0, HeaderSize + length, false) };
			VirtIORequest.SubmitAndWait(device, transmitQueue, buffers, wait, completionWaitIterations);
			return true;
		}
	}

	public int ReceivePacket(byte[] packet)
	{
		if (packet == null)
			throw new ArgumentNullException(nameof(packet));
		lock (sync)
		{
			ThrowIfDisposed();
			EnsureActive();
			try
			{
				if (!receiveQueue.Queue.TryComplete(out var completion))
					return 0;
				receivePending = false;
				var numBuffers = receiveMemory.Read16(10);
				// Older QEMU versions leave num_buffers zero when mergeable RX is
				// not negotiated. This driver posts one descriptor for the complete
				// packet, so zero is equivalent to one only in this non-mergeable mode.
				// Explicit multi-buffer counts remain invalid and quarantine the device.
				if (numBuffers > 1)
					throw new InvalidOperationException("VirtIO network packet used an unsupported number of receive buffers");
				if (completion.Length < HeaderSize || completion.Length > ReceiveBufferSize)
					throw new InvalidOperationException("VirtIO network completion has an invalid used length");
				var packetLength = completion.Length - HeaderSize;
				var result = packetLength > (uint)packet.Length ? -1 : (int)packetLength;
				if (result >= 0)
					for (var index = 0u; index < packetLength; index++)
						packet[index] = receiveMemory.Read8(HeaderSize + index);
				PostReceiveBuffer();
				return result;
			}
			catch
			{
				// A submitted RX buffer may still be device-owned. Do not clear,
				// reuse, or release it until the common device is reset.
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
				error = "VirtIO network device/queue disposal was not confirmed; packet buffers remain owned";
				return false;
			}

			var success = true;
			success &= TryDisposeMemory(ref receiveMemory, "receive", ref error);
			success &= TryDisposeMemory(ref transmitMemory, "transmit", ref error);
			if (success)
			{
				disposed = true;
				receivePending = false;
				initialized = false;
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

	private void PostReceiveBuffer()
	{
		if (receivePending)
			throw new InvalidOperationException("VirtIO receive buffer is already pending");
		receiveMemory.Clear();
		var buffers = new[] { new VirtIOQueueBuffer(receiveMemory, 0, ReceiveBufferSize, true) };
		try
		{
			if (!receiveQueue.Queue.TrySubmit(buffers, out _))
				throw new InvalidOperationException("VirtIO receive queue cannot accept a buffer");
			device.Notify(ReceiveQueueIndex);
			receivePending = true;
		}
		catch
		{
			// TrySubmit quarantines its own queue after a publication attempt. Abort
			// the common device as well so no other queue reuses related resources.
			device.Abort();
			throw;
		}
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
		if (!initialized || !device.IsActive || receiveQueue == null || transmitQueue == null || receiveMemory == null || transmitMemory == null)
			throw new InvalidOperationException("VirtIO network protocol is not active");
	}

	private void ThrowIfDisposed()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIONetProtocol));
	}
}

/// <summary>
/// Network feature policy: only VERSION_1, optional EVENT_IDX, and required MAC.
/// </summary>
public sealed class VirtIONetFeaturePolicy : IVirtIOFeaturePolicy
{
	public void Validate(VirtIOFeatureSet requested)
	{
		if (requested == null)
			throw new ArgumentNullException(nameof(requested));
		ValidateBits(requested, allowMac: true);
		if (!requested.IsSet(VirtIONetProtocol.MacFeature))
			throw new NotSupportedException("VirtIO network requires the MAC feature");
	}

	public void ValidateNegotiated(VirtIOFeatureSet requested, VirtIOFeatureSet negotiated)
	{
		ValidateBits(negotiated, allowMac: true);
		if (!negotiated.IsSet(VirtIONetProtocol.MacFeature))
			throw new InvalidOperationException("VirtIO network device did not offer the required MAC feature");
	}

	private static void ValidateBits(VirtIOFeatureSet features, bool allowMac)
	{
		for (var word = 0u; word < features.WordCount; word++)
		{
			var supported = word == 0 ? (1u << (int)VirtIODevice.EventIndexFeature) | (allowMac ? 1u << (int)VirtIONetProtocol.MacFeature : 0u) : 1u << (int)(VirtIODevice.Version1Feature - 32);
			if ((features.ReadWord(word) & ~supported) != 0)
				throw new NotSupportedException("Unsupported VirtIO network feature requested");
		}
	}
}
