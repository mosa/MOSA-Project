// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;

namespace Mosa.DeviceDriver.VirtIO;

public enum VirtIODeviceState : byte
{
	Reset,
	Initializing,
	FeaturesNegotiated,
	Active,
	Failed
}

/// <summary>
/// Transport-neutral VirtIO initialization and lifecycle coordination.
/// Device-specific setup occurs after FEATURES_OK verification and before DRIVER_OK.
/// </summary>
public sealed class VirtIODevice : IDisposable
{
	public const uint Version1Feature = 32;
	public const uint EventIndexFeature = 29;
	public const uint RingPackedFeature = 34;
	public const uint NotificationDataFeature = 38;
	public const uint IndirectDescriptorsFeature = 28;
	public const uint AccessPlatformFeature = 33;
	public const uint OrderPlatformFeature = 36;

	private readonly IVirtIOTransport transport;
	private readonly IVirtIOInitializationWait wait;
	private readonly IVirtIOFeaturePolicy featurePolicy;
	private readonly uint statusWaitIterations;
	private readonly object sync = new object();
	private readonly List<VirtIODeviceQueue> queues = new List<VirtIODeviceQueue>();
	private bool disposed;
	private bool resetRequired = true;
	private bool resetConfirmed = true;
	private bool lifecycleTransition;

	public VirtIODevice(IVirtIOTransport transport, IVirtIOInitializationWait wait, uint statusWaitIterations = 100000)
		: this(transport, wait, null, statusWaitIterations)
	{ }

	public VirtIODevice(IVirtIOTransport transport, IVirtIOInitializationWait wait, IVirtIOFeaturePolicy featurePolicy, uint statusWaitIterations = 100000)
	{
		this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
		this.wait = wait ?? throw new ArgumentNullException(nameof(wait));
		this.featurePolicy = featurePolicy;
		if (statusWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(statusWaitIterations));
		this.statusWaitIterations = statusWaitIterations;
		State = VirtIODeviceState.Reset;
	}

	public VirtIODeviceState State { get; private set; }

	public bool IsActive => State == VirtIODeviceState.Active;

	internal bool IsResetConfirmed { get { lock (sync) return resetConfirmed; } }

	internal bool IsDisposalComplete { get { lock (sync) return disposed; } }

	internal IVirtIOTransport Transport => transport;

	private VirtIOFeatureSet negotiatedFeatures;

	public VirtIOFeatureSet NegotiatedFeatures => negotiatedFeatures == null ? null : CopyFeatures(negotiatedFeatures);

	public IReadOnlyList<VirtIODeviceQueue> Queues
	{
		get { lock (sync) return queues.ToArray(); }
	}

	internal bool Owns(VirtIODeviceQueue queue)
	{
		if (queue == null)
			return false;
		lock (sync)
		{
			foreach (var candidate in queues)
				if (ReferenceEquals(candidate, queue))
					return true;
			return false;
		}
	}

	public void Initialize(VirtIOFeatureSet requestedFeatures, Action<VirtIODevice> deviceSpecificSetup)
	{
		if (requestedFeatures == null)
			throw new ArgumentNullException(nameof(requestedFeatures));
		if (deviceSpecificSetup == null)
			throw new ArgumentNullException(nameof(deviceSpecificSetup));

		lock (sync)
		{
			ThrowIfDisposed();
			if (resetRequired || State != VirtIODeviceState.Reset)
				throw new InvalidOperationException("VirtIO device requires a successful reset before initialization");
			State = VirtIODeviceState.Initializing;
			lifecycleTransition = true;
			try
			{
				WriteStatus(VirtIOStatus.Acknowledge);
				WriteStatus(VirtIOStatus.Acknowledge | VirtIOStatus.Driver);
				negotiatedFeatures = NegotiateFeatures(requestedFeatures);
				WriteStatus(ReadStatus() | VirtIOStatus.FeaturesOk);
				if ((ReadStatus() & VirtIOStatus.FeaturesOk) == 0)
					throw new InvalidOperationException("VirtIO device rejected the negotiated features");
				State = VirtIODeviceState.FeaturesNegotiated;

				deviceSpecificSetup(this);
				ThrowIfDisposed();
				if (State != VirtIODeviceState.FeaturesNegotiated || resetRequired)
					throw new InvalidOperationException("VirtIO device lifecycle changed during setup");
				Activate();
				resetRequired = false;
			}
			catch
			{
				FailInitialization();
				throw;
			}
			finally
			{
				lifecycleTransition = false;
			}
		}
	}

	public VirtIOQueue CreateQueue(ushort index, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering)
		=> CreateQueue(index, allocator, ordering, 0);

	public VirtIOQueue CreateQueue(ushort index, IVirtIOMemoryAllocator allocator, IVirtIOMemoryOrdering ordering, ushort requestedSize)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			try
			{
				if (State != VirtIODeviceState.FeaturesNegotiated)
					throw new InvalidOperationException("Virtqueues can only be created during device-specific setup");
				if (FindQueue(index) != null)
					throw new InvalidOperationException("VirtIO queue index was already configured");
				if (!transport.TryGetQueue(index, out var maximumSize, out var ready))
					throw new InvalidOperationException("Required VirtIO queue is unavailable");
				if (ready)
					throw new InvalidOperationException("VirtIO queue is already ready");
				if (maximumSize == 0 || maximumSize > VirtIOQueueLayout.MaximumSize)
					throw new InvalidOperationException("VirtIO queue maximum size is invalid");

				var size = requestedSize == 0 ? GetQueueSize(maximumSize) : requestedSize;
				if (!VirtIOQueueLayout.IsValidSize(size) || size > maximumSize)
					throw new ArgumentOutOfRangeException(nameof(requestedSize), "Requested VirtIO queue size exceeds the device maximum");
				var queue = new VirtIOQueue(size, allocator, ordering);
				queues.Add(new VirtIODeviceQueue(this, index, queue));
				queue.SetEventIndexEnabled(negotiatedFeatures.IsSet(EventIndexFeature));
				queue.MarkConfigured();
				transport.ConfigureQueue(index, size, queue.Addresses);
				transport.SetQueueReady(index, true);
				return queue;
			}
			catch
			{
				resetRequired = true;
				State = VirtIODeviceState.Failed;
				QuiesceQueues();
				throw;
			}
		}
	}

	public void Notify(ushort queueIndex, uint notificationData = 0)
	{
		lock (sync)
		{
			ThrowIfDisposed();
			if (!IsActive)
				throw new InvalidOperationException("VirtIO notifications require DRIVER_OK");
			if (FindQueue(queueIndex) == null)
				throw new ArgumentOutOfRangeException(nameof(queueIndex));
			transport.Notify(queueIndex, notificationData);
		}
	}

	public void Reset()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			ThrowIfLifecycleTransition();
			State = VirtIODeviceState.Failed;
			resetRequired = true;
			lifecycleTransition = true;
			try
			{
				QuiesceQueues();
				resetConfirmed = false;
				ResetTransport();
				resetConfirmed = true;
				ResetQueuesAfterConfirmedReset();
				negotiatedFeatures = null;
				resetRequired = false;
				State = VirtIODeviceState.Reset;
			}
			catch
			{
				State = VirtIODeviceState.Failed;
				resetRequired = true;
				throw;
			}
			finally
			{
				lifecycleTransition = false;
			}
		}
	}

	private VirtIOFeatureSet NegotiateFeatures(VirtIOFeatureSet requested)
	{
		if (requested.WordCount != 2)
			throw new NotSupportedException("Exactly two VirtIO feature words are required");
		if (!requested.IsSet(Version1Feature))
			throw new NotSupportedException("Legacy VirtIO devices are not supported");
		if (featurePolicy == null)
			ValidateRequestedFeatures(requested);
		else
			featurePolicy.Validate(requested);

		var offered = new VirtIOFeatureSet(requested.WordCount);
		for (var word = 0u; word < offered.WordCount; word++)
			offered.WriteWord(word, transport.ReadDeviceFeatures(word));
		if (!offered.IsSet(Version1Feature))
			throw new NotSupportedException("VirtIO device does not offer VERSION_1");

		var negotiated = new VirtIOFeatureSet(requested.WordCount);
		for (var word = 0u; word < negotiated.WordCount; word++)
			negotiated.WriteWord(word, requested.ReadWord(word));
		negotiated.Intersect(offered);
		if (!negotiated.IsSet(Version1Feature))
			throw new InvalidOperationException("VERSION_1 feature negotiation failed");
		featurePolicy?.ValidateNegotiated(requested, negotiated);
		for (var word = 0u; word < negotiated.WordCount; word++)
			transport.WriteDriverFeatures(word, negotiated.ReadWord(word));
		return CopyFeatures(negotiated);
	}

	private static void ValidateRequestedFeatures(VirtIOFeatureSet requested)
	{
		for (var word = 0u; word < requested.WordCount; word++)
		{
			var bits = requested.ReadWord(word);
			var supported = word == 0 ? 1u << (int)EventIndexFeature : 1u << (int)(Version1Feature - 32);
			if ((bits & ~supported) != 0)
				throw new NotSupportedException("The common core supports only EVENT_IDX and VERSION_1; device features require a device-specific policy");
		}
	}

	private static VirtIOFeatureSet CopyFeatures(VirtIOFeatureSet source)
	{
		var copy = new VirtIOFeatureSet(source.WordCount);
		for (var word = 0u; word < copy.WordCount; word++)
			copy.WriteWord(word, source.ReadWord(word));
		return copy;
	}

	private void Activate()
	{
		resetConfirmed = false;
		WriteStatus(ReadStatus() | VirtIOStatus.DriverOk);
		if ((ReadStatus() & VirtIOStatus.DriverOk) == 0)
			throw new InvalidOperationException("VirtIO device did not accept DRIVER_OK");
		foreach (var entry in queues)
			entry.Queue.MarkActive();
		State = VirtIODeviceState.Active;
	}

	private void ResetTransport()
	{
		resetConfirmed = false;
		transport.Reset();
		if (!wait.WaitUntil(() => transport.ReadStatus() == VirtIOStatus.Reset, statusWaitIterations))
			throw new InvalidOperationException("VirtIO device reset timed out");
		resetConfirmed = true;
	}

	private uint ReadStatus()
	{
		var status = transport.ReadStatus();
		ThrowIfFailedStatus(status);
		return status;
	}

	private void WriteStatus(uint status)
	{
		ThrowIfFailedStatus(transport.ReadStatus());
		transport.WriteStatus(status);
		ThrowIfFailedStatus(transport.ReadStatus());
	}

	private static void ThrowIfFailedStatus(uint status)
	{
		if ((status & (VirtIOStatus.Failed | VirtIOStatus.DeviceNeedsReset)) != 0)
			throw new InvalidOperationException("VirtIO device reported a fatal status");
	}

	internal void Abort()
	{
		lock (sync)
		{
			ThrowIfDisposed();
			FailInitialization();
		}
	}

	private void FailInitialization()
	{
		State = VirtIODeviceState.Failed;
		resetRequired = true;
		resetConfirmed = false;
		try
		{
			var status = transport.ReadStatus();
			if ((status & (VirtIOStatus.Failed | VirtIOStatus.DeviceNeedsReset)) == 0)
				transport.WriteStatus(status | VirtIOStatus.Failed);
		}
		catch
		{
			// Preserve the original initialization failure; reset is required before reuse.
		}
		QuiesceQueues();
	}

	private void QuiesceQueues()
	{
		foreach (var entry in queues)
			entry.Queue.MarkQuiesced();
	}

	private void ResetQueuesAfterConfirmedReset()
	{
		Exception firstError = null;
		for (var index = 0; index < queues.Count; index++)
		{
			try
			{
				queues[index].Queue.Reset();
			}
			catch (Exception exception)
			{
				if (firstError == null)
					firstError = exception;
			}
		}

		for (var index = queues.Count - 1; index >= 0; index--)
		{
			var queue = queues[index].Queue;
			try
			{
				queue.Dispose();
			}
			catch (Exception exception)
			{
				if (firstError == null)
					firstError = exception;
			}
			if (queue.IsDisposed)
				queues.RemoveAt(index);
		}
		if (firstError != null)
			throw firstError;
	}

	private VirtIODeviceQueue FindQueue(ushort index)
	{
		foreach (var entry in queues)
			if (entry.Index == index)
				return entry;
		return null;
	}

	private static ushort GetQueueSize(uint maximumSize)
	{
		uint size = 1;
		while (size <= maximumSize / 2 && size < VirtIOQueueLayout.MaximumSize)
			size *= 2;
		return (ushort)size;
	}

	private void ThrowIfDisposed()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIODevice));
	}

	private void ThrowIfLifecycleTransition()
	{
		if (lifecycleTransition)
			throw new InvalidOperationException("Reentrant VirtIO lifecycle transitions are not supported");
	}

	public void Dispose()
	{
		lock (sync)
		{
			if (disposed)
				return;
			ThrowIfLifecycleTransition();
			State = VirtIODeviceState.Failed;
			resetRequired = true;
			resetConfirmed = false;
			lifecycleTransition = true;
			try
			{
				QuiesceQueues();
				ResetTransport();
				ResetQueuesAfterConfirmedReset();
				if (queues.Count == 0)
				{
					disposed = true;
					State = VirtIODeviceState.Reset;
				}
			}
			catch
			{
				State = VirtIODeviceState.Failed;
				throw;
			}
			finally
			{
				lifecycleTransition = false;
			}
		}
	}
}
