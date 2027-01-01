// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>
/// Transport-neutral VirtIO network protocol with no offload features.
/// TX is synchronous; RX uses a fixed pool of independently reposted buffers.
/// </summary>
public sealed class VirtIONetProtocol : IVirtIONetDeviceProtocol
{
	public const uint MacFeature = 5;
	public const uint HeaderSize = 12;
	public const uint MaximumPacketSize = 1514;
	public const uint ReceiveBufferSize = HeaderSize + MaximumPacketSize;
	public const ushort ReceiveBufferCount = 8;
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
	private readonly IVirtIOMemory[] receiveBuffers = new IVirtIOMemory[ReceiveBufferCount];
	private readonly IVirtIOMemory[] headBuffers = new IVirtIOMemory[ReceiveBufferCount];
	private readonly int[] headSlots = new int[ReceiveBufferCount];
	private readonly uint[] receiveTokens = new uint[ReceiveBufferCount];
	private readonly bool[] receivePending = new bool[ReceiveBufferCount];
	private IVirtIOMemory transmitMemory;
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
		for (var index = 0; index < ReceiveBufferCount; index++)
			headSlots[index] = -1;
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
					current.CreateQueue(ReceiveQueueIndex, allocator, ordering, ReceiveBufferCount);
					current.CreateQueue(TransmitQueueIndex, allocator, ordering);
					receiveQueue = FindQueue(current, ReceiveQueueIndex);
					transmitQueue = FindQueue(current, TransmitQueueIndex);
				});
				var negotiatedMac = new byte[6];
				if (!VirtIOConfiguration.TryReadBytes(device.Transport, 0, negotiatedMac))
					throw new InvalidOperationException("VirtIO network MAC configuration did not stabilize");
				for (var index = 0; index < ReceiveBufferCount; index++)
					receiveBuffers[index] = allocator.Allocate(ReceiveBufferSize, 16);
				transmitMemory = allocator.Allocate(ReceiveBufferSize, 16);
				macAddress = negotiatedMac;
				initialized = true;
				for (var index = 0; index < ReceiveBufferCount; index++)
					PostReceiveBuffer(index);
			}
			catch
			{
				receiveQueue = null;
				transmitQueue = null;
				macAddress = null;
				initialized = false;
				ClearReceiveAssociations();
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
				var head = completion.DescriptorHead;
				if (head >= ReceiveBufferCount)
					throw new InvalidOperationException("VirtIO network completion has an invalid descriptor head");
				var slot = headSlots[head];
				var memory = headBuffers[head];
				if (slot < 0 || memory == null || !receivePending[slot] || completion.Token != receiveTokens[slot])
					throw new InvalidOperationException("VirtIO network completion does not match a posted receive buffer");
				headBuffers[head] = null;
				headSlots[head] = -1;
				receivePending[slot] = false;
				receiveTokens[slot] = 0;
				var numBuffers = memory.Read16(10);
				// Mergeable RX is not negotiated. Zero is accepted for older QEMU;
				// explicit multi-buffer packets remain invalid.
				if (numBuffers > 1)
					throw new InvalidOperationException("VirtIO network packet used an unsupported number of receive buffers");
				if (completion.Length < HeaderSize || completion.Length > ReceiveBufferSize)
					throw new InvalidOperationException("VirtIO network completion has an invalid used length");
				var packetLength = completion.Length - HeaderSize;
				var result = packetLength > (uint)packet.Length ? -1 : (int)packetLength;
				if (result >= 0)
					for (var index = 0u; index < packetLength; index++)
						packet[index] = memory.Read8(HeaderSize + index);
				PostReceiveBuffer(slot);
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
			for (var index = 0; index < ReceiveBufferCount; index++)
				success &= TryDisposeMemory(ref receiveBuffers[index], "receive", ref error);
			success &= TryDisposeMemory(ref transmitMemory, "transmit", ref error);
			if (success)
			{
				disposed = true;
				ClearReceiveAssociations();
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

	private void PostReceiveBuffer(int slot)
	{
		if (receivePending[slot])
			throw new InvalidOperationException("VirtIO receive buffer is already pending");
		var memory = receiveBuffers[slot];
		memory.Clear();
		var buffers = new[] { new VirtIOQueueBuffer(memory, 0, ReceiveBufferSize, true) };
		try
		{
			if (!receiveQueue.Queue.TrySubmit(buffers, out var token, out var head) || head >= ReceiveBufferCount || headBuffers[head] != null)
				throw new InvalidOperationException("VirtIO receive queue cannot accept a buffer with a unique descriptor head");
			headBuffers[head] = memory;
			headSlots[head] = slot;
			receiveTokens[slot] = token;
			receivePending[slot] = true;
			device.Notify(ReceiveQueueIndex);
		}
		catch
		{
			// TrySubmit quarantines its own queue after a publication attempt. Abort
			// the common device as well so no other queue reuses related resources.
			device.Abort();
			throw;
		}
	}

	private void ClearReceiveAssociations()
	{
		for (var index = 0; index < ReceiveBufferCount; index++)
		{
			headBuffers[index] = null;
			headSlots[index] = -1;
			receiveTokens[index] = 0;
			receivePending[index] = false;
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
		if (!initialized || !device.IsActive || receiveQueue == null || transmitQueue == null || transmitMemory == null)
			throw new InvalidOperationException("VirtIO network protocol is not active");
		for (var index = 0; index < ReceiveBufferCount; index++)
			if (receiveBuffers[index] == null)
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
