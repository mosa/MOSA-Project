// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.PCI;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Modern VirtIO PCI transport over direct memory-BAR mappings or explicit
/// alternate PCI-CFG windows. MSI-X, notification-data mode, and selective
/// queue reset are not enabled.
/// </summary>
public sealed class VirtIOPciTransport : IVirtIOTransport
{
	public const ushort VendorIDValue = 0x1AF4;
	public const ushort ModernDeviceIDBase = 0x1040;
	public const ushort ModernDeviceIDLimit = 0x107F;

	private readonly IVirtIOPciMappingSession mappings;
	private readonly IVirtIOPciRegisterRegion common;
	private readonly IVirtIOPciRegisterRegion notify;
	private readonly IVirtIOPciRegisterRegion isr;
	private readonly IVirtIOPciRegisterRegion device;
	private readonly VirtIOPciCapability deviceCapability;
	private readonly VirtIOPciCapability notifyCapability;
	private readonly IVirtIOInitializationWait wait;
	private readonly uint resetWaitIterations;
	private readonly ushort queueCount;
	private readonly bool[] queueConfigured;
	private readonly bool[] queueEnabled;
	private readonly object sync = new object();
	private ushort queueSelect;
	private bool queueSelected;
	private bool queueFailed;
	private bool resetConfirmed;
	private bool resetRequested;
	private bool disposeRequested;
	private bool releaseAttempted;
	private bool mappingsReleased;
	private uint pendingInterrupts;

	private VirtIOPciTransport(IVirtIOPciRegisterRegion common, IVirtIOPciRegisterRegion notify, IVirtIOPciRegisterRegion isr, IVirtIOPciRegisterRegion device, IVirtIOPciMappingSession mappings, VirtIOPciCapability deviceCapability, VirtIOPciCapability notifyCapability, IVirtIOInitializationWait wait, uint resetWaitIterations, uint deviceID)
	{
		this.common = common ?? throw new ArgumentNullException(nameof(common));
		this.notify = notify ?? throw new ArgumentNullException(nameof(notify));
		this.isr = isr ?? throw new ArgumentNullException(nameof(isr));
		this.device = device;
		this.mappings = mappings ?? throw new ArgumentNullException(nameof(mappings));
		this.wait = wait ?? throw new ArgumentNullException(nameof(wait));
		if (resetWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(resetWaitIterations));
		this.resetWaitIterations = resetWaitIterations;
		this.deviceCapability = deviceCapability;
		this.notifyCapability = notifyCapability;
		DeviceID = deviceID;
		queueCount = common.Read16(VirtIOPciCommonRegisters.NumQueues);
		queueConfigured = new bool[queueCount];
		queueEnabled = new bool[queueCount];
	}

	public uint DeviceID { get; }

	public uint VendorID => VendorIDValue;

	public ushort QueueCount => queueCount;

	public static bool TryGetDeviceID(ushort vendorID, ushort pciDeviceID, out uint deviceID, out string error)
	{
		deviceID = 0;
		error = null;
		if (vendorID != VendorIDValue)
		{
			error = "Not a VirtIO PCI device";
			return false;
		}
		if (pciDeviceID < ModernDeviceIDBase || pciDeviceID > ModernDeviceIDLimit)
		{
			error = "Only non-transitional modern VirtIO PCI device IDs are supported";
			return false;
		}
		deviceID = (uint)(pciDeviceID - ModernDeviceIDBase);
		if (deviceID == 0)
		{
			error = "VirtIO device ID zero is reserved";
			return false;
		}
		return true;
	}

	public static bool TryCreate(IVirtIOPciConfigurationSpace configuration, IReadOnlyList<VirtIOPciBar> bars, IVirtIOPciRegionMapper mapper, IVirtIOInitializationWait wait, uint resetWaitIterations, out VirtIOPciTransport transport, out string error)
	{
		transport = null;
		error = null;
		if (configuration == null)
			throw new ArgumentNullException(nameof(configuration));
		if (bars == null)
			throw new ArgumentNullException(nameof(bars));
		if (mapper == null)
			throw new ArgumentNullException(nameof(mapper));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (resetWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(resetWaitIterations));
		if ((PCIHeaderType)(configuration.Read8(PCIConfigurationHeader.HeaderType) & PCIConfigurationHeader.HeaderTypeLayoutMask) != PCIHeaderType.Endpoint)
		{
			error = "Modern VirtIO PCI transport requires an endpoint header type";
			return false;
		}
		if (!TryGetDeviceID(configuration.Read16(PCIConfigurationHeader.VendorID), configuration.Read16(PCIConfigurationHeader.DeviceID), out var deviceID, out error))
			return false;

		IVirtIOPciMappingSession session = null;
		try
		{
			var parsed = VirtIOPciCapabilities.ParseSet(configuration, bars, configuration.Read16(PCIConfigurationHeader.StatusRegister));
			if (!TrySelectCapabilities(parsed.Structures, bars, false, out var commonCapability, out var notifyCapability, out var isrCapability, out var deviceCapability, out error))
				return false;

			session = mapper.Map(bars, commonCapability, notifyCapability, isrCapability, deviceCapability);
			if (session == null)
			{
				error = "VirtIO PCI capabilities could not be mapped";
				return false;
			}
			var commonRegion = session.Common;
			var notifyRegion = session.Notify;
			var isrRegion = session.ISR;
			var deviceRegion = session.Device;
			ValidateRegion(commonCapability, commonRegion, VirtIOPciCommonRegisters.BaselineSize);
			ValidateRegion(notifyCapability, notifyRegion, 2);
			ValidateRegion(isrCapability, isrRegion, 1);
			if (deviceCapability != null)
				ValidateRegion(deviceCapability, deviceRegion, 0);
			else if (deviceRegion != null)
				throw new InvalidOperationException("Unexpected device configuration mapping");
			transport = new VirtIOPciTransport(commonRegion, notifyRegion, isrRegion, deviceRegion, session, deviceCapability, notifyCapability, wait, resetWaitIterations, deviceID);
			session = null; // Ownership transferred only after construction succeeds.
			return true;
		}
		catch (Exception exception)
		{
			error = exception.Message;
			transport = null;
			return false;
		}
		finally
		{
			if (session != null)
			{
				try
				{
					session.Dispose();
				}
				catch (Exception cleanupException)
				{
					error = error == null ? cleanupException.Message : error + "; mapping cleanup failed: " + cleanupException.Message;
				}
			}
		}
	}

	/// <summary>
	/// Creates a transport that programs a declared alternate PCI-CFG window for
	/// every register access. This does not implicitly retry a failed direct mapping.
	/// All users of a physical window must share the same configuration-space adapter;
	/// the adapter instance serializes complete selector/data transactions.
	/// </summary>
	public static bool TryCreateAlternate(IVirtIOPciConfigurationSpace configuration, IReadOnlyList<VirtIOPciBar> bars, IVirtIOInitializationWait wait, uint resetWaitIterations, out VirtIOPciTransport transport, out string error)
	{
		transport = null;
		error = null;
		if (configuration == null)
			throw new ArgumentNullException(nameof(configuration));
		if (bars == null)
			throw new ArgumentNullException(nameof(bars));
		if (wait == null)
			throw new ArgumentNullException(nameof(wait));
		if (resetWaitIterations == 0)
			throw new ArgumentOutOfRangeException(nameof(resetWaitIterations));
		if ((PCIHeaderType)(configuration.Read8(PCIConfigurationHeader.HeaderType) & PCIConfigurationHeader.HeaderTypeLayoutMask) != PCIHeaderType.Endpoint)
		{
			error = "Modern VirtIO PCI transport requires an endpoint header type";
			return false;
		}
		if (!TryGetDeviceID(configuration.Read16(PCIConfigurationHeader.VendorID), configuration.Read16(PCIConfigurationHeader.DeviceID), out var deviceID, out error))
			return false;

		IVirtIOPciMappingSession session = null;
		try
		{
			var parsed = VirtIOPciCapabilities.ParseSet(configuration, bars, configuration.Read16(PCIConfigurationHeader.StatusRegister));
			if (!TrySelectCapabilities(parsed.Structures, bars, true, out var commonCapability, out var notifyCapability, out var isrCapability, out var deviceCapability, out error))
				return false;
			VirtIOPciAlternateCapability alternate = null;
			for (var index = 0; index < parsed.AlternateAccess.Count; index++)
				if (parsed.AlternateAccess[index].IsUsable)
				{
					alternate = parsed.AlternateAccess[index];
					break;
				}
			if (alternate == null)
			{
				error = "A usable alternate VirtIO PCI configuration capability is missing";
				return false;
			}

			session = new VirtIOPciAlternateMappingSession(configuration, bars, alternate, commonCapability, notifyCapability, isrCapability, deviceCapability);
			transport = new VirtIOPciTransport(session.Common, session.Notify, session.ISR, session.Device, session, deviceCapability, notifyCapability, wait, resetWaitIterations, deviceID);
			session = null; // Ownership transferred only after construction succeeds.
			return true;
		}
		catch (Exception exception)
		{
			error = exception.Message;
			transport = null;
			return false;
		}
		finally
		{
			if (session != null)
			{
				try
				{
					session.Dispose();
				}
				catch (Exception cleanupException)
				{
					error = error == null ? cleanupException.Message : error + "; alternate window cleanup failed: " + cleanupException.Message;
				}
			}
		}
	}

	public uint ReadStatus()
	{
		lock (sync)
		{
			ThrowIfRegisterAccessProhibited();
			return ReadStatusCore();
		}
	}

	private uint ReadStatusCore()
	{
		var status = common.Read8(VirtIOPciCommonRegisters.DeviceStatus);
		if (resetRequested && status == VirtIOStatus.Reset)
			ConfirmReset();
		return status;
	}

	public void WriteStatus(uint value)
	{
		if (value > byte.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(value));
		lock (sync)
		{
			ThrowIfUnavailable();
			if (value == VirtIOStatus.Reset)
			{
				BeginReset();
				try
				{
					common.Write8(VirtIOPciCommonRegisters.DeviceStatus, (byte)value);
					resetRequested = true;
				}
				catch
				{
					resetRequested = false;
					throw;
				}
				return;
			}
			common.Write8(VirtIOPciCommonRegisters.DeviceStatus, (byte)value);
		}
	}

	public uint ReadDeviceFeatures(uint selector)
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			common.Write32(VirtIOPciCommonRegisters.DeviceFeatureSelect, selector);
			return common.Read32(VirtIOPciCommonRegisters.DeviceFeature);
		}
	}

	public void WriteDriverFeatures(uint selector, uint value)
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			common.Write32(VirtIOPciCommonRegisters.DriverFeatureSelect, selector);
			common.Write32(VirtIOPciCommonRegisters.DriverFeature, value);
		}
	}

	public bool TryGetQueue(ushort index, out uint maximumSize, out bool ready)
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			maximumSize = 0;
			ready = false;
			if (queueFailed || index >= queueCount)
				return false;
			try
			{
				SelectQueue(index);
				maximumSize = common.Read16(VirtIOPciCommonRegisters.QueueSize);
				ready = common.Read16(VirtIOPciCommonRegisters.QueueEnable) != 0;
				queueEnabled[index] = ready && queueConfigured[index];
				return maximumSize != 0;
			}
			catch
			{
				queueFailed = true;
				queueEnabled[index] = false;
				throw;
			}
		}
	}

	public void ConfigureQueue(ushort index, uint size, VirtIOQueueAddresses addresses)
	{
		if (size > ushort.MaxValue || !VirtIOQueueLayout.IsValidSize(size))
			throw new ArgumentOutOfRangeException(nameof(size));
		ValidateAddresses(size, addresses);
		lock (sync)
		{
			ThrowIfUnavailable();
			if (queueFailed)
				throw new InvalidOperationException("VirtIO PCI queue state requires device reset");
			if (index >= queueCount)
				throw new ArgumentOutOfRangeException(nameof(index));
			queueConfigured[index] = false;
			queueEnabled[index] = false;
			try
			{
				SelectQueue(index);
				if (common.Read16(VirtIOPciCommonRegisters.QueueEnable) != 0)
					throw new InvalidOperationException("Cannot reconfigure an enabled VirtIO PCI virtqueue");
				common.Write16(VirtIOPciCommonRegisters.QueueMsixVector, ushort.MaxValue);
				if (common.Read16(VirtIOPciCommonRegisters.QueueMsixVector) != ushort.MaxValue)
					throw new InvalidOperationException("VirtIO PCI queue MSI-X vector could not be disabled");
				var maximumSize = common.Read16(VirtIOPciCommonRegisters.QueueSize);
				if (maximumSize == 0 || size > maximumSize)
					throw new ArgumentOutOfRangeException(nameof(size));
				common.Write16(VirtIOPciCommonRegisters.QueueSize, (ushort)size);
				if (common.Read16(VirtIOPciCommonRegisters.QueueSize) != size)
					throw new InvalidOperationException("VirtIO PCI queue size was not accepted");
				WriteAddress(VirtIOPciCommonRegisters.QueueDescriptorLow, VirtIOPciCommonRegisters.QueueDescriptorHigh, addresses.Descriptor);
				WriteAddress(VirtIOPciCommonRegisters.QueueDriverLow, VirtIOPciCommonRegisters.QueueDriverHigh, addresses.Available);
				WriteAddress(VirtIOPciCommonRegisters.QueueDeviceLow, VirtIOPciCommonRegisters.QueueDeviceHigh, addresses.Used);
				ReadAddress(VirtIOPciCommonRegisters.QueueDescriptorLow, VirtIOPciCommonRegisters.QueueDescriptorHigh, addresses.Descriptor);
				ReadAddress(VirtIOPciCommonRegisters.QueueDriverLow, VirtIOPciCommonRegisters.QueueDriverHigh, addresses.Available);
				ReadAddress(VirtIOPciCommonRegisters.QueueDeviceLow, VirtIOPciCommonRegisters.QueueDeviceHigh, addresses.Used);
				queueConfigured[index] = true;
			}
			catch
			{
				queueFailed = true;
				queueEnabled[index] = false;
				throw;
			}
		}
	}

	public void SetQueueReady(ushort index, bool ready)
	{
		if (!ready)
			throw new NotSupportedException("Modern VirtIO PCI forbids writing zero to queue_enable; reset the device instead");
		lock (sync)
		{
			ThrowIfUnavailable();
			if (queueFailed)
				throw new InvalidOperationException("VirtIO PCI queue state requires device reset");
			if (index >= queueCount)
				throw new ArgumentOutOfRangeException(nameof(index));
			if (!queueConfigured[index])
				throw new InvalidOperationException("VirtIO PCI virtqueue must be completely configured before enable");
			try
			{
				SelectQueue(index);
				common.Write16(VirtIOPciCommonRegisters.QueueEnable, 1);
				if (common.Read16(VirtIOPciCommonRegisters.QueueEnable) == 0)
					throw new InvalidOperationException("VirtIO PCI virtqueue enable was not accepted");
				queueEnabled[index] = true;
			}
			catch
			{
				queueFailed = true;
				queueEnabled[index] = false;
				throw;
			}
		}
	}

	public void Notify(ushort index, uint notificationData)
	{
		if (notificationData != 0)
			throw new NotSupportedException("VirtIO PCI notification-data mode is not supported");
		lock (sync)
		{
			ThrowIfUnavailable();
			if (queueFailed)
				throw new InvalidOperationException("VirtIO PCI queue state requires device reset");
			if (index >= queueCount)
				throw new ArgumentOutOfRangeException(nameof(index));
			if (!queueConfigured[index] || !queueEnabled[index])
				throw new InvalidOperationException("Cannot notify an unconfirmed VirtIO PCI virtqueue");
			try
			{
				SelectQueue(index);
				if (common.Read16(VirtIOPciCommonRegisters.QueueEnable) == 0)
					throw new InvalidOperationException("Cannot notify a disabled VirtIO PCI virtqueue");
				var queueOffset = common.Read16(VirtIOPciCommonRegisters.QueueNotifyOffset);
				var offset = (ulong)queueOffset * notifyCapability.NotifyMultiplier;
				if (offset > notifyCapability.Length || 2 > notifyCapability.Length - offset)
					throw new InvalidOperationException("VirtIO PCI notification lies outside its capability");
				if (offset > notify.Size || 2 > notify.Size - offset)
					throw new InvalidOperationException("VirtIO PCI notification lies outside its mapped region");
				if (notifyCapability.Offset > ulong.MaxValue - offset)
					throw new InvalidOperationException("VirtIO PCI notification address overflows");
				if (((notifyCapability.Offset + offset) & 1) != 0)
					throw new InvalidOperationException("VirtIO PCI notification address is not aligned");
				notify.Write16(offset, index);
			}
			catch
			{
				queueFailed = true;
				queueEnabled[index] = false;
				throw;
			}
		}
	}

	public uint ReadConfigGeneration()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			return common.Read8(VirtIOPciCommonRegisters.ConfigGeneration);
		}
	}

	public byte ReadConfig8(uint offset) => ReadDeviceConfig(offset, 1, 1, region => region.Read8(offset));

	public ushort ReadConfig16(uint offset) => ReadDeviceConfig(offset, 2, 2, region => region.Read16(offset));

	public uint ReadConfig32(uint offset) => ReadDeviceConfig(offset, 4, 4, region => region.Read32(offset));

	public ulong ReadConfig64(uint offset)
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			ValidateDeviceConfig(offset, 8, 4);
			return device.Read32(offset) | (ulong)device.Read32(offset + 4) << 32;
		}
	}

	public void WriteConfig8(uint offset, byte value) => WriteDeviceConfig(offset, 1, 1, region => region.Write8(offset, value));

	public void WriteConfig16(uint offset, ushort value) => WriteDeviceConfig(offset, 2, 2, region => region.Write16(offset, value));

	public void WriteConfig32(uint offset, uint value) => WriteDeviceConfig(offset, 4, 4, region => region.Write32(offset, value));

	public uint ReadInterruptStatus()
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			// The hardware read clears all ISR bits. Return all software-pending bits.
			pendingInterrupts |= isr.Read8(0);
			return pendingInterrupts;
		}
	}

	public void AcknowledgeInterrupt(uint handledMask)
	{
		if ((handledMask & ~3u) != 0)
			throw new ArgumentOutOfRangeException(nameof(handledMask));
		lock (sync)
		{
			ThrowIfUnavailable();
			if ((handledMask & ~pendingInterrupts) != 0)
				throw new ArgumentOutOfRangeException(nameof(handledMask), "Interrupt bits were not reported by an ISR read");
			// No device write exists: the ISR read already acknowledged these bits.
			pendingInterrupts &= ~handledMask;
		}
	}

	public void Reset()
	{
		lock (sync)
		{
			ThrowIfRegisterAccessProhibited();
			BeginReset();
			try
			{
				common.Write8(VirtIOPciCommonRegisters.DeviceStatus, (byte)VirtIOStatus.Reset);
				resetRequested = true;
			}
			catch
			{
				resetRequested = false;
				throw;
			}
		}
	}

	public bool TryDispose(out string error)
	{
		lock (sync)
		{
			error = null;
			if (mappingsReleased)
				return true;
			if (releaseAttempted)
				return ReleaseMappings(out error);
			disposeRequested = true;
			try
			{
				BeginReset();
				common.Write8(VirtIOPciCommonRegisters.DeviceStatus, (byte)VirtIOStatus.Reset);
				resetRequested = true;
				if (!wait.WaitUntil(() => ReadStatusCore() == VirtIOStatus.Reset, resetWaitIterations))
				{
					error = "VirtIO PCI device reset timed out before mapping release";
					return false;
				}
				return ReleaseMappings(out error);
			}
			catch (Exception exception)
			{
				error = exception.Message;
				return false;
			}
		}
	}

	private bool ReleaseMappings(out string error)
	{
		error = null;
		releaseAttempted = true;
		disposeRequested = true;
		try
		{
			mappings.Dispose();
			mappingsReleased = true;
			return true;
		}
		catch (Exception exception)
		{
			// Retry only the mapper release. Never access a potentially invalidated region.
			error = exception.Message;
			return false;
		}
	}

	private T ReadDeviceConfig<T>(uint offset, uint width, uint alignment, Func<IVirtIOPciRegisterRegion, T> read)
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			ValidateDeviceConfig(offset, width, alignment);
			return read(device);
		}
	}

	private void WriteDeviceConfig(uint offset, uint width, uint alignment, Action<IVirtIOPciRegisterRegion> write)
	{
		lock (sync)
		{
			ThrowIfUnavailable();
			ValidateDeviceConfig(offset, width, alignment);
			write(device);
		}
	}

	private void ValidateDeviceConfig(uint offset, uint width, uint alignment)
	{
		if ((offset & (alignment - 1)) != 0)
			throw new ArgumentException("Device configuration access is not aligned", nameof(offset));
		if (deviceCapability == null || device == null)
			throw new InvalidOperationException("This VirtIO PCI device has no device-specific configuration capability");
		if (offset > deviceCapability.Length || width > deviceCapability.Length - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		if (offset > device.Size || width > device.Size - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
	}

	private void SelectQueue(ushort index)
	{
		if (queueSelected && queueSelect == index)
			return;
		queueSelected = false;
		common.Write16(VirtIOPciCommonRegisters.QueueSelect, index);
		if (common.Read16(VirtIOPciCommonRegisters.QueueSelect) != index)
			throw new InvalidOperationException("VirtIO PCI queue selection was not accepted");
		queueSelect = index;
		queueSelected = true;
	}

	private void WriteAddress(uint lowRegister, uint highRegister, ulong address)
	{
		common.Write32(lowRegister, (uint)address);
		common.Write32(highRegister, (uint)(address >> 32));
	}

	private void ReadAddress(uint lowRegister, uint highRegister, ulong expected)
	{
		var actual = common.Read32(lowRegister) | (ulong)common.Read32(highRegister) << 32;
		if (actual != expected)
			throw new InvalidOperationException("VirtIO PCI queue address was not accepted");
	}

	private void BeginReset()
	{
		resetConfirmed = false;
		resetRequested = false;
		queueSelected = false;
		queueSelect = 0;
		queueFailed = true;
		Array.Clear(queueConfigured, 0, queueConfigured.Length);
		Array.Clear(queueEnabled, 0, queueEnabled.Length);
	}

	private void ConfirmReset()
	{
		// The initial implementation is polling-only. Reapply VIRTIO_MSI_NO_VECTOR
		// after every reset and before any feature/queue operation is permitted.
		common.Write16(VirtIOPciCommonRegisters.ConfigMsixVector, ushort.MaxValue);
		if (common.Read16(VirtIOPciCommonRegisters.ConfigMsixVector) != ushort.MaxValue)
			throw new InvalidOperationException("VirtIO PCI config MSI-X vector could not be disabled");
		resetConfirmed = true;
		resetRequested = false;
		queueSelected = false;
		queueSelect = 0;
		queueFailed = false;
		pendingInterrupts = 0;
		Array.Clear(queueConfigured, 0, queueConfigured.Length);
		Array.Clear(queueEnabled, 0, queueEnabled.Length);
	}

	private void ThrowIfRegisterAccessProhibited()
	{
		if (mappingsReleased || releaseAttempted || disposeRequested)
			throw new ObjectDisposedException(nameof(VirtIOPciTransport));
	}

	private void ThrowIfUnavailable()
	{
		ThrowIfRegisterAccessProhibited();
		if (!resetConfirmed)
			throw new InvalidOperationException("VirtIO PCI device requires reset before use");
	}

	private static void ValidateAddresses(uint size, VirtIOQueueAddresses addresses)
	{
		ValidateAddress(addresses.Descriptor, VirtIOQueueLayout.DescriptorSize((ushort)size), VirtIOQueueLayout.DescriptorAlignment);
		ValidateAddress(addresses.Available, VirtIOQueueLayout.AvailableSize((ushort)size), VirtIOQueueLayout.AvailableAlignment);
		ValidateAddress(addresses.Used, VirtIOQueueLayout.UsedSize((ushort)size), VirtIOQueueLayout.UsedAlignment);
	}

	private static void ValidateAddress(ulong address, uint size, uint alignment)
	{
		if ((address & (alignment - 1)) != 0)
			throw new ArgumentException("Virtqueue address is not correctly aligned", nameof(address));
		if (address > ulong.MaxValue - (size - 1))
			throw new ArgumentOutOfRangeException(nameof(address), "Virtqueue device address range overflows");
	}

	private static bool TrySelectCapabilities(IReadOnlyList<VirtIOPciCapability> capabilities, IReadOnlyList<VirtIOPciBar> bars, bool allowIO, out VirtIOPciCapability common, out VirtIOPciCapability notify, out VirtIOPciCapability isr, out VirtIOPciCapability device, out string error)
	{
		common = VirtIOPciCapabilities.FindFirst(capabilities, bars, VirtIOPciCapabilityType.Common, allowIO, VirtIOPciCommonRegisters.BaselineSize, 4);
		notify = VirtIOPciCapabilities.FindFirst(capabilities, bars, VirtIOPciCapabilityType.Notify, allowIO, 2, 2);
		isr = VirtIOPciCapabilities.FindFirst(capabilities, bars, VirtIOPciCapabilityType.ISR, allowIO, 1, 1);
		device = VirtIOPciCapabilities.FindFirst(capabilities, bars, VirtIOPciCapabilityType.Device, allowIO, 0, 4);
		error = null;
		if (common == null || notify == null || isr == null)
		{
			error = HasMalformedCapability(capabilities, VirtIOPciCapabilityType.Common) || HasMalformedCapability(capabilities, VirtIOPciCapabilityType.Notify) || HasMalformedCapability(capabilities, VirtIOPciCapabilityType.ISR)
				? "A required modern VirtIO PCI capability is malformed"
				: "Required modern VirtIO PCI capabilities are missing or unsupported";
			return false;
		}
		if (device == null && HasMalformedCapability(capabilities, VirtIOPciCapabilityType.Device))
		{
			error = "The VirtIO PCI device configuration capability is malformed";
			return false;
		}
		if (!notify.HasNotifyMultiplier)
		{
			error = "VirtIO PCI notification capability has no multiplier";
			return false;
		}
		return true;
	}

	private static bool HasMalformedCapability(IReadOnlyList<VirtIOPciCapability> capabilities, VirtIOPciCapabilityType type)
	{
		for (var index = 0; index < capabilities.Count; index++)
			if (capabilities[index].Type == type && !capabilities[index].IsUsable)
				return true;
		return false;
	}

	private static void ValidateRegion(VirtIOPciCapability capability, IVirtIOPciRegisterRegion region, ulong minimumLength)
	{
		if (region == null || region.Size < capability.Length || region.Size < minimumLength)
			throw new InvalidOperationException("Mapped VirtIO PCI region is smaller than its capability");
	}
}
