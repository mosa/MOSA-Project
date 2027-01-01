// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO.Devices;

public enum VirtIOInputRole : byte
{
	Unsupported,
	Keyboard,
	RelativePointer,
}

public readonly struct VirtIOInputEvent
{
	public ushort Type { get; }
	public ushort Code { get; }
	public int Value { get; }

	public VirtIOInputEvent(ushort type, ushort code, int value)
	{
		Type = type;
		Code = code;
		Value = value;
	}
}

/// <summary>Transport-neutral VirtIO input event queue with preposted fixed buffers.</summary>
public sealed class VirtIOInputProtocol : IDisposable
{
	public const ushort EventQueueIndex = 0;
	public const ushort StatusQueueIndex = 1;
	public const ushort QueueSize = 64;
	public const uint EventSize = 8;
	public const byte ConfigSelect = 0;
	public const byte ConfigSubselect = 1;
	public const byte ConfigSize = 2;
	public const uint ConfigPayload = 8;
	public const uint MaximumPayload = 128;
	public const byte SelectDeviceIDs = 0x03;
	public const byte SelectEventBits = 0x11;
	public const ushort EventSynchronization = 0;
	public const ushort EventKey = 1;
	public const ushort EventRelative = 2;
	public const ushort EventAbsolute = 3;
	public const ushort SynchronizationReport = 0;
	public const ushort SynchronizationDropped = 3;

	private readonly VirtIODevice device;
	private readonly IVirtIOMemoryAllocator allocator;
	private readonly IVirtIOMemoryOrdering ordering;
	private readonly object sync = new object();
	private readonly IVirtIOMemory[] buffers = new IVirtIOMemory[QueueSize];
	private readonly IVirtIOMemory[] headBuffers = new IVirtIOMemory[QueueSize];
	private readonly int[] headSlots = new int[QueueSize];
	private readonly uint[] tokens = new uint[QueueSize];
	private readonly bool[] pending = new bool[QueueSize];
	private VirtIODeviceQueue eventQueue;
	private bool initializationAttempted;
	private bool initialized;
	private bool disposed;

	public VirtIOInputProtocol(IVirtIOTransport transport, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering)
		: this(new VirtIODevice(transport, wait, new VirtIOInputFeaturePolicy()), wait, allocator, ordering)
	{ }

	internal VirtIOInputProtocol(IVirtIOFrameworkRuntime runtime)
		: this(runtime?.Transport ?? throw new ArgumentNullException(nameof(runtime)), runtime.Wait, runtime.Allocator, runtime.Ordering)
	{ }

	internal VirtIOInputProtocol(VirtIODevice device, IVirtIOInitializationWait wait, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering)
	{
		this.device = device ?? throw new ArgumentNullException(nameof(device));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		this.allocator = allocator ?? throw new ArgumentNullException(nameof(allocator));
		this.ordering = ordering ?? throw new ArgumentNullException(nameof(ordering));
		for (var index = 0; index < QueueSize; index++)
			headSlots[index] = -1;
	}

	public VirtIOInputRole Role { get; private set; }

	public ushort Product { get; private set; }

	public ushort Version { get; private set; }

	public void Initialize()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			if (initialized || device.IsActive || initializationAttempted)
				throw new InvalidOperationException("VirtIO input protocol cannot be initialized twice without replacement");
			initializationAttempted = true;
			try
			{
				device.Reset();
				Role = QueryRole(device.Transport, out var product, out var version);
				Product = product;
				Version = version;
				if (Role == VirtIOInputRole.Unsupported)
					throw new NotSupportedException("VirtIO input role is not a supported keyboard or relative pointer");
				var features = new VirtIOFeatureSet();
				features.Set(VirtIODevice.Version1Feature);
				device.Initialize(features, current =>
				{
					current.CreateQueue(EventQueueIndex, allocator, ordering, QueueSize);
					eventQueue = FindQueue(current, EventQueueIndex);
				});
				for (var index = 0; index < buffers.Length; index++)
				{
					buffers[index] = allocator.Allocate(EventSize, 8);
					if (buffers[index].Size < EventSize)
						throw new InvalidOperationException("VirtIO input event buffer is too small");
				}
				initialized = true;
				for (var index = 0; index < buffers.Length; index++)
					Post(index);
			}
			catch
			{
				initialized = false;
				eventQueue = null;
				device.Abort();
				throw;
			}
		}
	}

	public bool TryPoll(out VirtIOInputEvent inputEvent)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			EnsureActive();
			inputEvent = default;
			try
			{
				if (!eventQueue.Queue.TryComplete(out var completion))
					return false;
				var head = completion.DescriptorHead;
				if (head >= QueueSize)
					throw new InvalidOperationException("VirtIO input completion has an invalid descriptor head");
				var slot = headSlots[head];
				var memory = headBuffers[head];
				if (slot < 0 || memory == null || !pending[slot] || completion.Token != tokens[slot])
					throw new InvalidOperationException("VirtIO input completion does not match a preposted buffer");
				if (completion.Length != EventSize)
					throw new InvalidOperationException("VirtIO input event must be exactly eight bytes");
				headBuffers[head] = null;
				headSlots[head] = -1;
				pending[slot] = false;
				tokens[slot] = 0;
				inputEvent = new VirtIOInputEvent(memory.Read16(0), memory.Read16(2), unchecked((int)memory.Read32(4)));
				Post(slot);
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
				error = "VirtIO input device reset was not confirmed; event buffers remain owned";
				return false;
			}
			var success = true;
			for (var index = 0; index < buffers.Length; index++)
			{
				try
				{
					buffers[index]?.Dispose();
					buffers[index] = null;
					pending[index] = false;
					tokens[index] = 0;
					headBuffers[index] = null;
					headSlots[index] = -1;
				}
				catch (Exception exception)
				{
					success = false;
					error = error == null ? exception.Message : error + "; " + exception.Message;
				}
			}
			if (success)
			{
				disposed = true;
				initialized = false;
				eventQueue = null;
			}
			return success;
		}
	}

	public void Dispose() => TryDispose(out _);

	private void Post(int index)
	{
		if (pending[index])
			throw new InvalidOperationException("VirtIO input buffer is already pending");
		var memory = buffers[index];
		memory.Clear();
		var descriptors = new[] { new VirtIOQueueBuffer(memory, 0, EventSize, true) };
		if (!eventQueue.Queue.TrySubmit(descriptors, out var token, out var head) || head >= QueueSize || headBuffers[head] != null)
			throw new InvalidOperationException("VirtIO input descriptor head is already associated with a buffer");
		headBuffers[head] = memory;
		headSlots[head] = index;
		tokens[index] = token;
		pending[index] = true;
		device.Notify(EventQueueIndex);
	}

	private void EnsureActive()
	{
		if (!initialized || !device.IsActive || eventQueue == null)
			throw new InvalidOperationException("VirtIO input protocol is not active");
	}

	private void ThrowIfDisposed()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIOInputProtocol));
	}

	private static VirtIODeviceQueue FindQueue(VirtIODevice device, ushort index)
	{
		foreach (var queue in device.Queues)
			if (queue.Index == index)
				return queue;
		throw new InvalidOperationException("VirtIO input event queue was not configured");
	}

	public static VirtIOInputRole QueryRole(IVirtIOTransport transport, out ushort product, out ushort version)
	{
		if (transport == null)
			throw new ArgumentNullException(nameof(transport));
		product = 0;
		version = 0;
		var ids = ReadConfiguration(transport, SelectDeviceIDs, 0, 8);
		product = Read16(ids, 4);
		version = Read16(ids, 6);
		var keyboard = ReadConfiguration(transport, SelectEventBits, EventKey, MaximumPayload);
		var relative = ReadConfiguration(transport, SelectEventBits, EventRelative, MaximumPayload);
		var absolute = ReadConfiguration(transport, SelectEventBits, EventAbsolute, MaximumPayload);
		var hasKeys = HasBit(keyboard, 30) && HasBit(keyboard, 28); // A and Enter
		var hasMotion = HasBit(relative, 0) && HasBit(relative, 1); // REL_X and REL_Y
		var hasButtons = HasBit(keyboard, 0x110) && HasBit(keyboard, 0x111);
		var hasAbsolute = HasBit(absolute, 0) || HasBit(absolute, 1);
		if (hasMotion && hasButtons && !hasAbsolute)
			return VirtIOInputRole.RelativePointer;
		if (hasKeys && !hasMotion && !hasAbsolute)
			return VirtIOInputRole.Keyboard;
		return VirtIOInputRole.Unsupported;
	}

	private static byte[] ReadConfiguration(IVirtIOTransport transport, byte select, ushort subselect, uint maximum)
	{
		if (subselect > byte.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(subselect));
		transport.WriteConfig8(ConfigSelect, select);
		transport.WriteConfig8(ConfigSubselect, (byte)subselect);
		for (var attempt = 0; attempt < VirtIOConfiguration.DefaultRetries; attempt++)
		{
			var before = transport.ReadConfigGeneration();
			var size = transport.ReadConfig8(ConfigSize);
			if (size > maximum)
				throw new InvalidOperationException("VirtIO input configuration payload exceeds the supported bound");
			var payload = new byte[size];
			for (var index = 0; index < payload.Length; index++)
				payload[index] = transport.ReadConfig8(ConfigPayload + (uint)index);
			var after = transport.ReadConfigGeneration();
			if (before == after)
				return payload;
		}
		throw new InvalidOperationException("VirtIO input configuration did not stabilize");
	}

	private static ushort Read16(byte[] bytes, int offset)
	{
		if (offset < 0 || bytes.Length - offset < 2)
			throw new InvalidOperationException("VirtIO input configuration payload is too short");
		return (ushort)(bytes[offset] | bytes[offset + 1] << 8);
	}

	private static bool HasBit(byte[] bitmap, int bit)
	{
		var index = bit >> 3;
		return index >= 0 && index < bitmap.Length && (bitmap[index] & (1 << (bit & 7))) != 0;
	}
}

public sealed class VirtIOInputFeaturePolicy : IVirtIOFeaturePolicy
{
	public void Validate(VirtIOFeatureSet requested)
	{
		if (requested.WordCount != 2 || !requested.IsSet(VirtIODevice.Version1Feature) || requested.ReadWord(0) != 0 || requested.ReadWord(1) != 1)
			throw new NotSupportedException("VirtIO input supports only modern VERSION_1 without optional common features");
	}

	public void ValidateNegotiated(VirtIOFeatureSet requested, VirtIOFeatureSet negotiated)
	{
		if (!negotiated.IsSet(VirtIODevice.Version1Feature) || negotiated.ReadWord(0) != 0 || negotiated.ReadWord(1) != 1)
			throw new InvalidOperationException("VirtIO input feature negotiation failed");
	}
}
