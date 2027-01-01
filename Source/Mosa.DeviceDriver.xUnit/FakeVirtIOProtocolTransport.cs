// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.Devices;

namespace Mosa.DeviceDriver.xUnit;

/// <summary>
/// Host-only transport that exposes queue DMA regions for protocol completion fakes.
/// </summary>
internal sealed class FakeVirtIOProtocolTransport : IVirtIOTransport
{
	private readonly Dictionary<ushort, QueueState> queues = new Dictionary<ushort, QueueState>();

	public FakeVirtIOProtocolTransport(uint deviceID, params ushort[] queueIndices)
	{
		DeviceID = deviceID;
		foreach (var index in queueIndices)
			queues[index] = new QueueState();
	}

	public uint DeviceID { get; }

	public uint VendorID => 0x1AF4;

	public uint Status { get; private set; }

	public uint[] OfferedFeatures { get; } = new uint[2];

	public uint[] DriverFeatures { get; } = new uint[2];

	public byte[] Configuration { get; } = new byte[256];

	public Dictionary<(byte Select, byte Subselect), byte[]> InputConfigurations { get; } = new Dictionary<(byte, byte), byte[]>();

	public uint QueueMaximumSize { get; set; } = 8;

	public List<string> Operations { get; } = new List<string>();

	public bool FailCompletionWait { get; set; }

	public int FailNotifyAtOrAfter { get; set; } = -1;

	public bool FailReset { get; set; }

	public int NotifyCount { get; private set; }

	public uint ReadStatus() => Status;

	public void WriteStatus(uint value)
	{
		Status = value;
		Operations.Add($"status:{value}");
	}

	public uint ReadDeviceFeatures(uint selector) => selector < OfferedFeatures.Length ? OfferedFeatures[selector] : 0;

	public void WriteDriverFeatures(uint selector, uint value)
	{
		DriverFeatures[selector] = value;
		Operations.Add($"features:{selector}:{value}");
	}

	public bool TryGetQueue(ushort index, out uint maximumSize, out bool ready)
	{
		if (!queues.TryGetValue(index, out var queue))
		{
			maximumSize = 0;
			ready = false;
			return false;
		}
		maximumSize = QueueMaximumSize;
		ready = queue.Ready;
		return true;
	}

	public void ConfigureQueue(ushort index, uint size, VirtIOQueueAddresses addresses)
	{
		var queue = queues[index];
		queue.Size = size;
		queue.Addresses = addresses;
		Operations.Add($"configure:{index}:{size}");
	}

	public void SetQueueReady(ushort index, bool ready)
	{
		queues[index].Ready = ready;
		Operations.Add($"ready:{index}:{ready}");
	}

	public void Notify(ushort index, uint notificationData)
	{
		Operations.Add($"notify:{index}");
		if (FailNotifyAtOrAfter >= 0 && NotifyCount++ >= FailNotifyAtOrAfter)
			throw new InvalidOperationException("Injected VirtIO notification failure");
	}

	public uint ReadConfigGeneration() => 0;

	public byte ReadConfig8(uint offset)
	{
		if (InputConfigurations.Count == 0)
			return Configuration[offset];
		if (offset == VirtIOInputProtocol.ConfigSelect)
			return Configuration[offset];
		if (offset == VirtIOInputProtocol.ConfigSubselect)
			return Configuration[offset];
		var key = (Configuration[VirtIOInputProtocol.ConfigSelect], Configuration[VirtIOInputProtocol.ConfigSubselect]);
		if (!InputConfigurations.TryGetValue(key, out var payload))
			payload = Array.Empty<byte>();
		if (offset == VirtIOInputProtocol.ConfigSize)
			return (byte)payload.Length;
		if (offset < VirtIOInputProtocol.ConfigPayload)
			return 0;
		var index = offset - VirtIOInputProtocol.ConfigPayload;
		return index < payload.Length ? payload[index] : (byte)0;
	}

	public ushort ReadConfig16(uint offset) => (ushort)(ReadConfig8(offset) | ReadConfig8(offset + 1) << 8);

	public uint ReadConfig32(uint offset) => ReadConfig16(offset) | (uint)ReadConfig16(offset + 2) << 16;

	public ulong ReadConfig64(uint offset) => ReadConfig32(offset) | (ulong)ReadConfig32(offset + 4) << 32;

	public void WriteConfig8(uint offset, byte value)
	{
		Configuration[offset] = value;
		if (offset == VirtIOInputProtocol.ConfigSize && InputConfigurations.Count != 0)
			throw new InvalidOperationException("Input configuration size is read-only");
	}

	public void WriteConfig16(uint offset, ushort value)
	{
		WriteConfig8(offset, (byte)value);
		WriteConfig8(offset + 1, (byte)(value >> 8));
	}

	public void WriteConfig32(uint offset, uint value)
	{
		WriteConfig16(offset, (ushort)value);
		WriteConfig16(offset + 2, (ushort)(value >> 16));
	}

	public uint ReadInterruptStatus() => 0;

	public void AcknowledgeInterrupt(uint handledMask) { }

	public void Reset()
	{
		Operations.Add("reset");
		if (FailReset)
			throw new InvalidOperationException("Injected VirtIO reset failure");
		Status = 0;
		foreach (var queue in queues.Values)
			queue.Ready = false;
	}

	public bool TryDispose(out string error)
	{
		error = null;
		try
		{
			Reset();
			return true;
		}
		catch (Exception exception)
		{
			error = exception.Message;
			return false;
		}
	}

	public void Complete(ushort index, FakeVirtIOMemory available, FakeVirtIOMemory used, uint length)
	{
		var queue = queues[index];
		var availableIndex = (ushort)(available.Read16(2) - 1);
		var head = available.Read16(4 + (uint)(availableIndex % queue.Size) * 2);
		var usedIndex = used.Read16(2);
		var usedOffset = 4 + (uint)(usedIndex % queue.Size) * 8;
		used.Write32(usedOffset, head);
		used.Write32(usedOffset + 4, length);
		used.Write16(2, (ushort)(usedIndex + 1));
	}

	public uint GetQueueSize(ushort index) => queues[index].Size;

	public VirtIOQueueAddresses GetQueueAddresses(ushort index) => queues[index].Addresses;

	private sealed class QueueState
	{
		public bool Ready { get; set; }
		public uint Size { get; set; }
		public VirtIOQueueAddresses Addresses { get; set; }
	}
}

internal sealed class FakeVirtIOProtocolWait : IVirtIOInitializationWait
{
	public bool Result { get; set; } = true;

	public Action BeforePoll { get; set; }

	public bool WaitUntil(VirtIOStatusCondition condition, uint maximumIterations)
	{
		if (!Result)
			return false;
		for (var iteration = 0u; iteration < maximumIterations; iteration++)
		{
			BeforePoll?.Invoke();
			if (condition())
				return true;
		}
		return false;
	}
}
