// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;

namespace Mosa.DeviceDriver.VirtIO.PCI;

/// <summary>
/// Accesses one declared VirtIO structure through a shared alternate PCI-CFG window.
/// The configuration-space adapter is the lock shared by all of its windows.
/// </summary>
internal sealed class VirtIOPciConfigurationWindow : IVirtIOPciRegisterRegion
{
	private readonly IVirtIOPciConfigurationSpace configuration;
	private readonly VirtIOPciAlternateCapability alternate;
	private readonly VirtIOPciCapability target;
	private readonly VirtIOPciBar bar;
	private readonly object sync;
	private bool disposed;

	public VirtIOPciConfigurationWindow(IVirtIOPciConfigurationSpace configuration, VirtIOPciAlternateCapability alternate, VirtIOPciCapability target, IReadOnlyList<VirtIOPciBar> bars)
	{
		this.configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
		this.alternate = alternate ?? throw new ArgumentNullException(nameof(alternate));
		this.target = target ?? throw new ArgumentNullException(nameof(target));
		if (bars == null)
			throw new ArgumentNullException(nameof(bars));
		if (target.BarIndex >= bars.Count)
			throw new ArgumentException("Alternate PCI-CFG target BAR is unavailable", nameof(target));
		bar = bars[target.BarIndex] ?? throw new ArgumentException("Alternate PCI-CFG target BAR is unavailable", nameof(bars));
		sync = configuration is VirtIOPciControllerConfigurationSpace controllerSpace ? controllerSpace.Sync : configuration;
		if (!alternate.IsUsable || !target.IsUsable)
			throw new ArgumentException("Alternate PCI-CFG window or target capability is invalid", nameof(alternate));
		if (alternate.DataOffset > VirtIOPciCapabilities.ConfigurationSpaceSize - 4)
			throw new ArgumentOutOfRangeException(nameof(alternate));
	}

	public ulong Size => target.Length;

	public byte Read8(ulong offset)
	{
		lock (sync)
		{
			var absoluteOffset = Validate(offset, 1);
			ProgramWindow(absoluteOffset, 1);
			return configuration.Read8(alternate.DataOffset);
		}
	}

	public ushort Read16(ulong offset)
	{
		lock (sync)
		{
			var absoluteOffset = Validate(offset, 2);
			ProgramWindow(absoluteOffset, 2);
			return configuration.Read16(alternate.DataOffset);
		}
	}

	public uint Read32(ulong offset)
	{
		lock (sync)
		{
			var absoluteOffset = Validate(offset, 4);
			ProgramWindow(absoluteOffset, 4);
			return configuration.Read32(alternate.DataOffset);
		}
	}

	public void Write8(ulong offset, byte value)
	{
		lock (sync)
		{
			var absoluteOffset = Validate(offset, 1);
			ProgramWindow(absoluteOffset, 1);
			configuration.Write8(alternate.DataOffset, value);
		}
	}

	public void Write16(ulong offset, ushort value)
	{
		lock (sync)
		{
			var absoluteOffset = Validate(offset, 2);
			ProgramWindow(absoluteOffset, 2);
			configuration.Write16(alternate.DataOffset, value);
		}
	}

	public void Write32(ulong offset, uint value)
	{
		lock (sync)
		{
			var absoluteOffset = Validate(offset, 4);
			ProgramWindow(absoluteOffset, 4);
			configuration.Write32(alternate.DataOffset, value);
		}
	}

	public void Invalidate()
	{
		lock (sync)
			disposed = true;
	}

	private uint Validate(ulong offset, uint width)
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(VirtIOPciConfigurationWindow));
		if ((offset & (width - 1)) != 0)
			throw new ArgumentException("Alternate PCI-CFG access is not naturally aligned", nameof(offset));
		if (offset > Size || width > Size - offset)
			throw new ArgumentOutOfRangeException(nameof(offset));
		if (!bar.IsAssigned || bar.IsUpper)
			throw new InvalidOperationException("Alternate PCI-CFG target BAR is not assigned");
		if (target.Offset > bar.Size || offset > bar.Size - target.Offset || width > bar.Size - target.Offset - offset)
			throw new ArgumentOutOfRangeException(nameof(offset), "Alternate PCI-CFG access lies outside its target BAR");
		if (target.Offset > uint.MaxValue || offset > uint.MaxValue - target.Offset)
			throw new ArgumentOutOfRangeException(nameof(offset), "Alternate PCI-CFG offset exceeds the 32-bit window");
		var absoluteOffset = target.Offset + offset;
		if ((absoluteOffset & (width - 1)) != 0)
			throw new ArgumentException("Alternate PCI-CFG target offset is not aligned to the access width", nameof(offset));
		return (uint)absoluteOffset;
	}

	private void ProgramWindow(uint absoluteOffset, uint width)
	{
		configuration.Write8(alternate.CapabilityOffset + VirtIOPciAlternateCapability.BarSelectorOffset, target.BarIndex);
		configuration.Write32(alternate.CapabilityOffset + VirtIOPciAlternateCapability.LengthSelectorOffset, width);
		configuration.Write32(alternate.CapabilityOffset + VirtIOPciAlternateCapability.OffsetSelectorOffset, absoluteOffset);
		if (configuration.Read8(alternate.CapabilityOffset + VirtIOPciAlternateCapability.BarSelectorOffset) != target.BarIndex ||
			configuration.Read32(alternate.CapabilityOffset + VirtIOPciAlternateCapability.LengthSelectorOffset) != width ||
			configuration.Read32(alternate.CapabilityOffset + VirtIOPciAlternateCapability.OffsetSelectorOffset) != absoluteOffset)
			throw new InvalidOperationException("Device did not accept alternate PCI-CFG window settings");
	}
}
