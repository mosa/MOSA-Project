// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;

namespace Mosa.DeviceDriver.ISA;

// http://www.t13.org/Documents/UploadedDocuments/docs2004/d1572r3-EDD3.pdf
// http://mirrors.josefsipek.net/www.nondot.org/sabre/os/files/Disk/IDE-tech.html

/// <summary>
/// Implements an IDE controller in ATA PIO mode. It also implements the <see cref="IDiskControllerDevice"/> interface.
/// </summary>
//[ISADeviceDriver(AutoLoad = true, BasePort = 0x1F0, PortRange = 8, Platforms = PlatformArchitecture.X86AndX64)]
//[ISADeviceDriver(AutoLoad = false, BasePort = 0x170, PortRange = 8, ForceOption = "ide2", Platforms = PlatformArchitecture.X86AndX64)]
public class IDEController : BaseDeviceDriver, IDiskControllerDevice
{
	#region Definitions

	private struct IDECommand
	{
		internal const byte ReadSectorsWithRetry = 0x20;
		internal const byte WriteSectorsWithRetry = 0x30;
		internal const byte FlushCache = 0xE7;
		internal const byte FlushCacheExt = 0xEA;
		internal const byte IdentifyDrive = 0xEC;
	}

	private struct StatusRegister
	{
		internal const byte Busy = 1 << 7;
		internal const byte DeviceFault = 1 << 5;
		internal const byte DataRequest = 1 << 3;
		internal const byte Error = 1 << 0;
	}

	private struct IdentifyDrive
	{
		internal const uint CommandSetSupported83 = 83 * 2;
		internal const uint LbaSupported = 49 * 2;
		internal const uint MaxLBA28 = 60 * 2;
		internal const uint MaxLBA48 = 100 * 2;
		internal const uint SectorSizeInfo = 106 * 2;
		internal const uint LogicalSectorWords = 117 * 2;
	}

	#endregion Definitions

	public const uint DrivesPerController = 2;

	private const uint StatusPollLimit = 1_000_000;
	private const ulong LBA28SectorLimit = 1UL << 28;
	private const ulong LBA48SectorLimit = 1UL << 48;

	private IOPortReadWrite dataPort, featurePort, sectorCountPort, lbaLowPort, lbaMidPort, lbaHighPort, deviceHeadPort;
	private IOPortRead statusPort, altStatusPort;
	private IOPortWrite commandPort, controlPort;

	private enum AddressingMode
	{
		NotSupported,
		LBA28,
		LBA48
	}

	private enum SectorOperation
	{
		Read,
		Write
	}

	private struct DriveInfo
	{
		public bool Present;
		public ulong SectorCount;
		public uint SectorSize;
		public byte CacheFlushCommand;
		public AddressingMode AddressingMode;
	}

	private readonly DriveInfo[] driveInfo = new DriveInfo[DrivesPerController];

	public override void Initialize()
	{
		Device.Name = "IDE_0x" + Device.Resources.IOPortRegions[0].BaseIOPort.ToString("X");
		Device.ComponentID = Device.Resources.IOPortRegions[0].BaseIOPort;

		dataPort = Device.Resources.GetIOPortReadWrite(0, 0);
		featurePort = Device.Resources.GetIOPortReadWrite(0, 1);
		sectorCountPort = Device.Resources.GetIOPortReadWrite(0, 2);
		lbaLowPort = Device.Resources.GetIOPortReadWrite(0, 3);
		lbaMidPort = Device.Resources.GetIOPortReadWrite(0, 4);
		lbaHighPort = Device.Resources.GetIOPortReadWrite(0, 5);
		deviceHeadPort = Device.Resources.GetIOPortReadWrite(0, 6);
		commandPort = Device.Resources.GetIOPortWrite(0, 7);
		statusPort = Device.Resources.GetIOPortRead(0, 7);
		controlPort = Device.Resources.GetIOPortWrite(1, 0);
		altStatusPort = Device.Resources.GetIOPortRead(1, 0);

		MaximumDriveCount = DrivesPerController;

		for (var drive = 0; drive < DrivesPerController; drive++)
			driveInfo[drive] = default;
	}

	public override void Probe()
	{
		lbaLowPort.Write8(0x88);
		var found = lbaLowPort.Read8() == 0x88;

		Device.Status = found ? DeviceStatus.Available : DeviceStatus.NotFound;
	}

	public override void Start()
	{
		controlPort.Write8(2);

		for (byte drive = 0; drive < MaximumDriveCount; drive++)
			DoIdentifyDrive(drive);

		Device.Status = DeviceStatus.Online;
	}

	private void DoIdentifyDrive(byte index)
	{
		driveInfo[index] = default;

		deviceHeadPort.Write8((byte)(index == 0 ? 0xA0 : 0xB0));
		Delay400Nanoseconds();
		sectorCountPort.Write8(0);
		lbaLowPort.Write8(0);
		lbaMidPort.Write8(0);
		lbaHighPort.Write8(0);
		commandPort.Write8(IDECommand.IdentifyDrive);
		Delay400Nanoseconds();

		if (statusPort.Read8() == 0 || !WaitForDataRequest())
			return;

		if (lbaMidPort.Read8() != 0 || lbaHighPort.Read8() != 0)
			return;

		var info = new DataBlock(512);
		for (var word = 0U; word < 256; word++)
			info.SetUShort(word * 2, dataPort.Read16());

		Delay400Nanoseconds();
		if (!WaitForReadyStatus())
			return;

		var lbaSupported = (info.GetUShort(IdentifyDrive.LbaSupported) & 0x0200) != 0;
		var commandSet83 = info.GetUShort(IdentifyDrive.CommandSetSupported83);
		var commandSetValid = (commandSet83 & 0xC000) == 0x4000;
		var lba48Supported = commandSetValid && (commandSet83 & 0x0400) != 0;
		var cacheFlushCommand = commandSetValid && (commandSet83 & 0x2000) != 0 ? IDECommand.FlushCacheExt :
			commandSetValid && (commandSet83 & 0x1000) != 0 ? IDECommand.FlushCache : (byte)0;
		var lba28SectorCount = info.GetUInt32(IdentifyDrive.MaxLBA28);
		var addressingMode = AddressingMode.NotSupported;
		ulong sectorCount = 0;

		if (lba48Supported)
		{
			sectorCount = info.GetUInt32(IdentifyDrive.MaxLBA48) |
				((ulong)info.GetUInt32(IdentifyDrive.MaxLBA48 + 4) << 32);
			if (sectorCount > 0 && sectorCount <= LBA48SectorLimit)
				addressingMode = AddressingMode.LBA48;
		}

		if (addressingMode == AddressingMode.NotSupported && lbaSupported && lba28SectorCount > 0 && lba28SectorCount <= LBA28SectorLimit)
		{
			sectorCount = lba28SectorCount;
			addressingMode = AddressingMode.LBA28;
		}

		if (addressingMode == AddressingMode.NotSupported)
			return;

		var sectorSizeInfo = info.GetUShort(IdentifyDrive.SectorSizeInfo);
		var sectorSize = 512U;
		if ((sectorSizeInfo & 0xC000) == 0x4000 && (sectorSizeInfo & 0x1000) != 0)
		{
			var words = info.GetUInt32(IdentifyDrive.LogicalSectorWords);
			if (words <= 256 || words > uint.MaxValue / 2)
				return;

			sectorSize = words * 2;
		}

		driveInfo[index] = new DriveInfo
		{
			Present = true,
			SectorCount = sectorCount,
			SectorSize = sectorSize,
			CacheFlushCommand = cacheFlushCommand,
			AddressingMode = addressingMode
		};
	}

[Mosa.Runtime.NoSafePoint]
public override bool OnInterrupt() => false;

private void Delay400Nanoseconds()
{
	altStatusPort.Read8();
	altStatusPort.Read8();
	altStatusPort.Read8();
	altStatusPort.Read8();
}

	private bool WaitForReadyStatus()
	{
		for (var poll = 0U; poll < StatusPollLimit; poll++)
		{
			var status = statusPort.Read8();
			if (status == 0 || status == 0xFF)
				return false;

			if ((status & StatusRegister.Busy) != 0)
				continue;

			if ((status & (StatusRegister.Error | StatusRegister.DeviceFault)) != 0)
				return false;

			if ((status & StatusRegister.DataRequest) == 0)
				return true;
		}

		return false;
	}

	private bool WaitForDataRequest()
	{
		for (var poll = 0U; poll < StatusPollLimit; poll++)
		{
			var status = statusPort.Read8();
			if (status == 0 || status == 0xFF)
				return false;

			if ((status & StatusRegister.Busy) != 0)
				continue;

			if ((status & (StatusRegister.Error | StatusRegister.DeviceFault)) != 0)
				return false;

			if ((status & StatusRegister.DataRequest) != 0)
				return true;
		}

		return false;
	}

	private bool DoCacheFlush(uint drive)
	{
		commandPort.Write8(driveInfo[drive].CacheFlushCommand);
		Delay400Nanoseconds();
		return WaitForReadyStatus();
	}

	private bool PerformLBA28(SectorOperation operation, uint drive, ulong lba, DataBlock sector, uint offset)
	{
		if (lba >= LBA28SectorLimit)
			return false;

		deviceHeadPort.Write8((byte)(0xE0 | (drive << 4) | ((lba >> 24) & 0x0F)));
		Delay400Nanoseconds();
		featurePort.Write8(0);
		sectorCountPort.Write8(1);
		lbaHighPort.Write8((byte)(lba >> 16));
		lbaMidPort.Write8((byte)(lba >> 8));
		lbaLowPort.Write8((byte)lba);
		commandPort.Write8(operation == SectorOperation.Write ? IDECommand.WriteSectorsWithRetry : IDECommand.ReadSectorsWithRetry);
		Delay400Nanoseconds();
		return TransferSectorData(operation, drive, sector, offset);
	}

	private bool PerformLBA48(SectorOperation operation, uint drive, ulong lba, DataBlock sector, uint offset)
	{
		if (lba >= LBA48SectorLimit)
			return false;

		deviceHeadPort.Write8((byte)(0x40 | (drive << 4)));
		Delay400Nanoseconds();
		featurePort.Write8(0);
		sectorCountPort.Write8(0);
		lbaLowPort.Write8((byte)(lba >> 24));
		lbaMidPort.Write8((byte)(lba >> 32));
		lbaHighPort.Write8((byte)(lba >> 40));
		featurePort.Write8(0);
		sectorCountPort.Write8(1);
		lbaLowPort.Write8((byte)lba);
		lbaMidPort.Write8((byte)(lba >> 8));
		lbaHighPort.Write8((byte)(lba >> 16));
		commandPort.Write8((byte)(operation == SectorOperation.Write ? 0x34 : 0x24));
		Delay400Nanoseconds();
		return TransferSectorData(operation, drive, sector, offset);
	}

	private bool TransferSectorData(SectorOperation operation, uint drive, DataBlock sector, uint offset)
	{
		if (!WaitForDataRequest())
			return false;

		var words = driveInfo[drive].SectorSize / 2;
		if (operation == SectorOperation.Read)
		{
			for (var index = 0U; index < words; index++)
				sector.SetUShort(offset + index * 2, dataPort.Read16());
		}
		else
		{
			for (var index = 0U; index < words; index++)
				dataPort.Write16(sector.GetUShort(offset + index * 2));
		}

		Delay400Nanoseconds();
		if (!WaitForReadyStatus())
			return false;

		return operation != SectorOperation.Write || driveInfo[drive].CacheFlushCommand == 0 || DoCacheFlush(drive);
	}

	#region IDiskControllerDevice

	public uint MaximumDriveCount { get; private set; }

	public bool Open(uint drive) => drive < MaximumDriveCount && driveInfo[drive].Present;

	public bool Release(uint drive) => true;

	public uint GetSectorSize(uint drive)
	{
		if (drive >= MaximumDriveCount || !driveInfo[drive].Present)
			return 0;

		return driveInfo[drive].SectorSize;
	}

	public ulong GetTotalSectors(uint drive) => drive < MaximumDriveCount && driveInfo[drive].Present ? driveInfo[drive].SectorCount : 0;

	public bool CanWrite(uint drive) => drive < MaximumDriveCount && driveInfo[drive].Present;

	public bool ReadBlock(uint drive, ulong block, uint count, byte[] data) => TransferBlock(SectorOperation.Read, drive, block, count, data);

	public bool WriteBlock(uint drive, ulong block, uint count, byte[] data) => TransferBlock(SectorOperation.Write, drive, block, count, data);

	private bool TransferBlock(SectorOperation operation, uint drive, ulong block, uint count, byte[] data)
	{
		if (drive >= MaximumDriveCount || !driveInfo[drive].Present || data == null)
			return false;

		var driveState = driveInfo[drive];
		var byteCount = (ulong)count * driveState.SectorSize;
		if (byteCount > (ulong)data.Length || block > driveState.SectorCount || count > driveState.SectorCount - block)
			return false;

		var addressLimit = driveState.AddressingMode == AddressingMode.LBA28 ? LBA28SectorLimit : LBA48SectorLimit;
		if (block > addressLimit || count > addressLimit - block)
			return false;

		var sector = new DataBlock(data);
		lock (DriverLock)
		{
			for (var index = 0U; index < count; index++)
			{
				var lba = block + index;
				var offset = index * driveState.SectorSize;
				var success = driveState.AddressingMode switch
				{
					AddressingMode.LBA28 => PerformLBA28(operation, drive, lba, sector, offset),
					AddressingMode.LBA48 => PerformLBA48(operation, drive, lba, sector, offset),
					_ => false
				};

				if (!success)
					return false;
			}
		}

		return true;
	}

	#endregion IDiskControllerDevice
}
