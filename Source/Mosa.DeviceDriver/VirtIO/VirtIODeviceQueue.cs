// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// Associates a transport queue index with its owned split virtqueue.
/// </summary>
public sealed class VirtIODeviceQueue
{
	private readonly VirtIODevice owner;

	public ushort Index { get; }

	public VirtIOQueue Queue { get; }

	public VirtIODeviceQueue(ushort index, VirtIOQueue queue)
		: this(null, index, queue)
	{ }

	internal VirtIODeviceQueue(VirtIODevice owner, ushort index, VirtIOQueue queue)
	{
		this.owner = owner;
		Index = index;
		Queue = queue ?? throw new System.ArgumentNullException(nameof(queue));
	}

	internal bool BelongsTo(VirtIODevice device) => owner != null && ReferenceEquals(owner, device);
}
