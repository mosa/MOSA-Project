// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.PCI;
using Mosa.Runtime;

namespace Mosa.DeviceDriver.PCI.VirtIO;

/// <summary>
/// Describes a generic VirtIO device.
/// </summary>
public class VirtIODevice
{
	private readonly string devName;
	private readonly PCIDeviceConfiguration configuration;
	private readonly IPCIController pciController;
	private readonly ConstrainedPointer devBar;
	private readonly uint devOff;
	private readonly ConstrainedPointer notifyCapabilityBar;
	private readonly uint notifyCapabilityOffset;
	private readonly uint notifyCapabilitySize;
	private readonly uint notifyOffMultiplier;
	private readonly uint commonConfigurationSize;
	private ConstrainedPointer isrCapabilityBar;
	private uint isrCapabilityOffset;
	private bool isrCapabilityFound;
	private readonly Pointer responseBuffer;

	public bool Initialized { get; private set; }

	public VirtIOQueue[] VirtQueues { get; private set; }

	public ConstrainedPointer DeviceConfigurationPointer { get; private set; }

	public uint DeviceConfigurationOffset { get; private set; }

	public uint DeviceConfigurationSize { get; private set; }

	public VirtIODevice(Device device)
	{
		devName = device.Name;
		configuration = (PCIDeviceConfiguration)device.Configuration;
		pciController = configuration.Controller;

		if (configuration.RevisionID < 1)
			throw new InvalidOperationException($"[{devName}] unsupported VirtIO PCI revision");

		if (configuration.Capabilities == null)
			throw new InvalidOperationException($"[{devName}] VirtIO PCI capabilities are missing");

		var commonFound = false;
		var notifyFound = false;
		var deviceFound = false;

		foreach (var capability in configuration.Capabilities)
		{
			if (capability.Capability != 0x09)
				continue;

			var configType = pciController.ReadConfig8(configuration, (byte)(capability.Offset + 3));
			if (configType != VirtIOConfigurationCapabilities.Common && configType != VirtIOConfigurationCapabilities.Notify
				&& configType != VirtIOConfigurationCapabilities.ISR && configType != VirtIOConfigurationCapabilities.Device)
				continue;
			var bar = pciController.ReadConfig8(configuration, (byte)(capability.Offset + 4));
			var offset = pciController.ReadConfig32(configuration, (byte)(capability.Offset + 8));

			if (bar >= configuration.BaseAddresses.Length)
				throw new InvalidOperationException($"[{devName}] invalid VirtIO PCI BAR index");

			var pciBar = configuration.BaseAddresses[bar];
			if (pciBar == null || pciBar.Region != AddressType.Memory)
				throw new InvalidOperationException($"[{devName}] VirtIO capability BAR is not memory-mapped");

			switch (configType)
			{
			case VirtIOConfigurationCapabilities.Common:
				var commonSize = pciController.ReadConfig32(configuration, (byte)(capability.Offset + 12));
				if (offset > pciBar.Size || commonSize < 56 || commonSize > pciBar.Size - offset)
					throw new InvalidOperationException($"[{devName}] invalid VirtIO common configuration range");
				devBar = HAL.GetPhysicalMemory(pciBar.Address, pciBar.Size);
				devOff = offset;
				commonConfigurationSize = commonSize;
				commonFound = true;
				break;
			case VirtIOConfigurationCapabilities.Notify:
				var notifySize = pciController.ReadConfig32(configuration, (byte)(capability.Offset + 12));
				if (offset > pciBar.Size || notifySize < 2 || notifySize > pciBar.Size - offset)
					throw new InvalidOperationException($"[{devName}] invalid VirtIO notify configuration range");
				notifyCapabilityBar = HAL.GetPhysicalMemory(pciBar.Address, pciBar.Size);
				notifyCapabilityOffset = offset;
				notifyCapabilitySize = notifySize;
				notifyOffMultiplier = pciController.ReadConfig32(configuration, (byte)(capability.Offset + 16));
				notifyFound = true;
				break;
				case VirtIOConfigurationCapabilities.ISR:
					if (offset >= pciBar.Size)
						throw new InvalidOperationException($"[{devName}] invalid VirtIO ISR capability offset");
					isrCapabilityBar = HAL.GetPhysicalMemory(pciBar.Address, pciBar.Size);
					isrCapabilityOffset = offset;
					isrCapabilityFound = true;
					break;
				case VirtIOConfigurationCapabilities.Device:
					var deviceConfigurationSize = pciController.ReadConfig32(configuration, (byte)(capability.Offset + 12));
					if (offset > pciBar.Size || deviceConfigurationSize == 0 || deviceConfigurationSize > pciBar.Size - offset)
						throw new InvalidOperationException($"[{devName}] invalid VirtIO device configuration range");
					DeviceConfigurationPointer = HAL.GetPhysicalMemory(pciBar.Address, pciBar.Size);
					DeviceConfigurationOffset = offset;
					DeviceConfigurationSize = deviceConfigurationSize;
					deviceFound = true;
					break;
			}
		}

		if (!commonFound || !notifyFound || !deviceFound)
			throw new InvalidOperationException($"[{devName}] required VirtIO PCI capabilities are missing");

		responseBuffer = HAL.AllocateDmaMemory(512, 16).Address;
	}

	[NoSafePoint]
	public byte ReadInterruptStatus() => isrCapabilityFound ? isrCapabilityBar.Read8(isrCapabilityOffset) : (byte)0;

	public byte ReadConfigurationGeneration()
	{
		if (commonConfigurationSize <= VirtIOPCICommonConfiguration.ConfigGeneration)
			throw new InvalidOperationException($"[{devName}] VirtIO common configuration omits the generation field");

		return devBar.Read8(devOff + VirtIOPCICommonConfiguration.ConfigGeneration);
	}

	public void StartInitialize()
	{
		if (Initialized)
			return;

		devBar.Write8(devOff + VirtIOPCICommonConfiguration.DeviceStatus, VirtIOFlags.Reset);
		while (devBar.Read8(devOff + VirtIOPCICommonConfiguration.DeviceStatus) != VirtIOFlags.Reset) { }

		devBar.Write8(devOff + VirtIOPCICommonConfiguration.DeviceStatus, VirtIOFlags.Acknowledge);
		devBar.Write8(devOff + VirtIOPCICommonConfiguration.DeviceStatus, VirtIOFlags.Acknowledge | VirtIOFlags.Driver);
	}

	public uint ReadDeviceFeatures(uint featureSelect)
	{
		devBar.Write32(devOff + VirtIOPCICommonConfiguration.DeviceFeatureSelect, featureSelect);
		return devBar.Read32(devOff + VirtIOPCICommonConfiguration.DeviceFeature);
	}

	public void SelectFeatures(uint featureSelect, uint features)
	{
		if (Initialized)
			throw new InvalidOperationException($"[{devName}] cannot change features after initialization");

		devBar.Write32(devOff + VirtIOPCICommonConfiguration.DriverFeatureSelect, featureSelect);
		devBar.Write32(devOff + VirtIOPCICommonConfiguration.DriverFeature, features);
	}

	public void EndInitialize()
	{
		if (Initialized)
			return;

		var featuresOk = (byte)(devBar.Read8(devOff + VirtIOPCICommonConfiguration.DeviceStatus) | VirtIOFlags.FeaturesOk);

		devBar.Write8(devOff + VirtIOPCICommonConfiguration.DeviceStatus, featuresOk);

		if (devBar.Read8(devOff + VirtIOPCICommonConfiguration.DeviceStatus) != featuresOk)
			throw new InvalidOperationException($"[{devName}] device rejected negotiated features");

		var queues = devBar.Read16(devOff + VirtIOPCICommonConfiguration.NumQueues);

		VirtQueues = new VirtIOQueue[queues];

		for (ushort i = 0; i < queues; i++)
		{
			devBar.Write16(devOff + VirtIOPCICommonConfiguration.QueueSelect, i);

			var size = devBar.Read16(devOff + VirtIOPCICommonConfiguration.QueueSize);

			if (size == 0)
			{
				HAL.DebugWriteLine("[" + devName + "] virtqueue has size of 0");
				continue;
			}

			var queue = new VirtIOQueue(size);
			var queueBufferAddress = queue.Buffer.ToUInt64();

			devBar.Write64(devOff + VirtIOPCICommonConfiguration.QueueDesc, queueBufferAddress);
			devBar.Write64(devOff + VirtIOPCICommonConfiguration.QueueDriver, queueBufferAddress + queue.DescriptorSize);
			devBar.Write64(devOff + VirtIOPCICommonConfiguration.QueueDevice, queueBufferAddress + queue.UsedOffset);
			devBar.Write16(devOff + VirtIOPCICommonConfiguration.QueueEnable, 1);

			VirtQueues[i] = queue;
		}
	}

	public void Start()
	{
		if (Initialized)
			return;

		devBar.Write8(devOff + VirtIOPCICommonConfiguration.DeviceStatus, (byte)(devBar.Read8(devOff + VirtIOPCICommonConfiguration.DeviceStatus) | VirtIOFlags.DriverOk));

		Initialized = true;
	}

	public void NotifyQueue(ushort queue)
	{
		devBar.Write16(devOff + VirtIOPCICommonConfiguration.QueueSelect, queue);
		var queueNotifyOff = devBar.Read16(devOff + VirtIOPCICommonConfiguration.QueueNotifyOff);
		var relativeOffset = (ulong)queueNotifyOff * notifyOffMultiplier;
		if (relativeOffset + 2 > notifyCapabilitySize || relativeOffset > uint.MaxValue - notifyCapabilityOffset)
			throw new InvalidOperationException($"[{devName}] VirtIO queue notification is outside its capability");

		var offset = notifyCapabilityOffset + (uint)relativeOffset;
		if (offset > notifyCapabilityBar.Size || notifyCapabilityBar.Size - offset < 2)
			throw new InvalidOperationException($"[{devName}] VirtIO queue notification is outside its BAR");

		notifyCapabilityBar.Write16(offset, queue);
	}

	public uint SendRequest(ushort queue, Pointer request, uint requestLength)
	{
		if (!Initialized)
			throw new InvalidOperationException($"[{devName}] VirtIO device is not started");

		if (VirtQueues == null || queue >= VirtQueues.Length || VirtQueues[queue] == null)
			throw new InvalidOperationException($"[{devName}] VirtIO queue {queue} is unavailable");

		Internal.MemorySet(responseBuffer, 0, 512);
		var virtQueue = VirtQueues[queue];
		var previousUsedIndex = virtQueue.Submit(request, requestLength, responseBuffer, 512);
		NotifyQueue(queue);
		virtQueue.WaitForCompletion(previousUsedIndex);

		return responseBuffer.Load32();
	}

	/// <summary>Read a field from the most recent synchronous response.</summary>
	public uint ReadResponse32(uint offset)
	{
		if (offset > 508 || (offset & 3) != 0)
			throw new ArgumentOutOfRangeException(nameof(offset));
		return responseBuffer.Load32(offset);
	}
}
