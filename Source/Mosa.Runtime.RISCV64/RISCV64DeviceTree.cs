// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.RISCV64;

public struct RISCV64MemoryReservation
{
	public ulong Address;
	public ulong Size;
}

public struct RISCV64MmioDevice
{
	public ulong Address;
	public ulong Size;
	public uint Interrupt;
	public uint InterruptParent;
}

/// <summary>Platform resources discovered from a flattened device tree.</summary>
public struct RISCV64PlatformInventory
{
	public const int MaximumReservationCount = 16;
	public const int MaximumMmioDeviceCount = 8;
	public ulong RamAddress;
	public ulong RamSize;
	public ulong UartAddress;
	public uint UartInterrupt;
	public ulong PlicAddress;
	public ulong PlicSize;
	public uint MaximumInterrupt;
	public ulong TimerFrequency;
	public uint ProcessorCount;
	public uint BootHartId;
	public uint SupervisorContext;
	public uint DeviceTreeSize;
	public ulong PoweroffAddress;
	public uint PoweroffOffset;
	public uint PoweroffValue;
	public ulong FirmwareConfigurationAddress;
	public ulong FirmwareConfigurationSize;
	public bool FirmwareConfigurationDmaCoherent;
	public ulong RtcAddress;
	public ulong RtcSize;
	public uint MmioDeviceCount;
	public RISCV64MmioDevice MmioDevice0;
	public RISCV64MmioDevice MmioDevice1;
	public RISCV64MmioDevice MmioDevice2;
	public RISCV64MmioDevice MmioDevice3;
	public RISCV64MmioDevice MmioDevice4;
	public RISCV64MmioDevice MmioDevice5;
	public RISCV64MmioDevice MmioDevice6;
	public RISCV64MmioDevice MmioDevice7;
	public uint ReservationCount;
	public RISCV64MemoryReservation Reservation0;
	public RISCV64MemoryReservation Reservation1;
	public RISCV64MemoryReservation Reservation2;
	public RISCV64MemoryReservation Reservation3;
	public RISCV64MemoryReservation Reservation4;
	public RISCV64MemoryReservation Reservation5;
	public RISCV64MemoryReservation Reservation6;
	public RISCV64MemoryReservation Reservation7;
	public RISCV64MemoryReservation Reservation8;
	public RISCV64MemoryReservation Reservation9;
	public RISCV64MemoryReservation Reservation10;
	public RISCV64MemoryReservation Reservation11;
	public RISCV64MemoryReservation Reservation12;
	public RISCV64MemoryReservation Reservation13;
	public RISCV64MemoryReservation Reservation14;
	public RISCV64MemoryReservation Reservation15;

	public readonly RISCV64MmioDevice GetMmioDevice(int index)
	{
		if ((uint)index >= MmioDeviceCount || (uint)index >= MaximumMmioDeviceCount)
			throw new System.ArgumentOutOfRangeException(nameof(index));
		return index switch
		{
			0 => MmioDevice0,
			1 => MmioDevice1,
			2 => MmioDevice2,
			3 => MmioDevice3,
			4 => MmioDevice4,
			5 => MmioDevice5,
			6 => MmioDevice6,
			7 => MmioDevice7,
			_ => throw new System.ArgumentOutOfRangeException(nameof(index)),
		};
	}

	public void SetMmioDevice(int index, RISCV64MmioDevice device)
	{
		if ((uint)index >= MaximumMmioDeviceCount)
			throw new System.ArgumentOutOfRangeException(nameof(index));
		switch (index)
		{
			case 0: MmioDevice0 = device; break;
			case 1: MmioDevice1 = device; break;
			case 2: MmioDevice2 = device; break;
			case 3: MmioDevice3 = device; break;
			case 4: MmioDevice4 = device; break;
			case 5: MmioDevice5 = device; break;
			case 6: MmioDevice6 = device; break;
			case 7: MmioDevice7 = device; break;
		}
		if (index >= MmioDeviceCount)
			MmioDeviceCount = (uint)index + 1;
	}

	public readonly RISCV64MemoryReservation GetReservation(int index)
	{
		if ((uint)index >= ReservationCount || (uint)index >= MaximumReservationCount)
			throw new System.ArgumentOutOfRangeException(nameof(index));
		return index switch
		{
			0 => Reservation0,
			1 => Reservation1,
			2 => Reservation2,
			3 => Reservation3,
			4 => Reservation4,
			5 => Reservation5,
			6 => Reservation6,
			7 => Reservation7,
			8 => Reservation8,
			9 => Reservation9,
			10 => Reservation10,
			11 => Reservation11,
			12 => Reservation12,
			13 => Reservation13,
			14 => Reservation14,
			15 => Reservation15,
			_ => throw new System.ArgumentOutOfRangeException(nameof(index)),
		};
	}

	public void SetReservation(int index, RISCV64MemoryReservation reservation)
	{
		if ((uint)index >= MaximumReservationCount)
			throw new System.ArgumentOutOfRangeException(nameof(index));
		switch (index)
		{
			case 0: Reservation0 = reservation; break;
			case 1: Reservation1 = reservation; break;
			case 2: Reservation2 = reservation; break;
			case 3: Reservation3 = reservation; break;
			case 4: Reservation4 = reservation; break;
			case 5: Reservation5 = reservation; break;
			case 6: Reservation6 = reservation; break;
			case 7: Reservation7 = reservation; break;
			case 8: Reservation8 = reservation; break;
			case 9: Reservation9 = reservation; break;
			case 10: Reservation10 = reservation; break;
			case 11: Reservation11 = reservation; break;
			case 12: Reservation12 = reservation; break;
			case 13: Reservation13 = reservation; break;
			case 14: Reservation14 = reservation; break;
			case 15: Reservation15 = reservation; break;
		}
		if (index >= ReservationCount)
			ReservationCount = (uint)index + 1;
	}
}

/// <summary>
/// Bounded reader for the single-hart RISC-V platform inventory. Unsupported or
/// ambiguous firmware descriptions are rejected instead of probed blindly.
/// </summary>
public static partial class RISCV64DeviceTree
{
	public static bool TryParse<TReader>(TReader tree, ulong maximumSize, out RISCV64PlatformInventory inventory)
		where TReader : struct, IRISCV64DeviceTreeReader =>
		Parser<TReader>.TryParse(tree, maximumSize, 0, out inventory);

	public static bool TryParse<TReader>(TReader tree, ulong maximumSize, ulong bootHartId, out RISCV64PlatformInventory inventory)
		where TReader : struct, IRISCV64DeviceTreeReader =>
		Parser<TReader>.TryParse(tree, maximumSize, bootHartId, out inventory);

	internal static uint Read32<TReader>(TReader tree, uint offset) where TReader : struct, IRISCV64DeviceTreeReader =>
		Parser<TReader>.Read32(tree, offset);

	private struct Parser<TReader> where TReader : struct, IRISCV64DeviceTreeReader
	{
		private const uint Magic = 0xD00DFEED;
		private const uint BeginNode = 1;
		private const uint EndNode = 2;
		private const uint Property = 3;
		private const uint Nop = 4;
		private const uint End = 9;
		private const int MaximumDepth = 32;

		private TReader tree;
		private uint totalSize;
		private uint structureEnd;
		private uint stringsOffset;
		private uint stringsEnd;
		private RISCV64PlatformInventory inventory;
		private bool foundRam;
		private bool foundUart;
		private bool foundPlic;
		private bool foundTimer;
		private bool foundFirmwareConfiguration;
		private bool foundRtc;
		private uint cpuIntcPhandle = UInt32Max;
		private uint plicPhandle = UInt32Max;
		private uint uartInterruptParent = UInt32Max;
		private uint plicSupervisorIrq = UInt32Max;
		private uint plicInterruptsExtendedOffset;
		private uint plicInterruptsExtendedLength;
		private ulong uartSize;
		private uint poweroffRegmap = UInt32Max;
		private uint poweroffOffset = UInt32Max;
		private uint poweroffValue = UInt32Max;
		private uint poweroffMask = UInt32Max;
		private uint sysconPhandle = UInt32Max;
		private ulong sysconAddress;
		private ulong sysconSize;
		private const uint UInt32Max = 0xFFFFFFFF;

		public Parser(TReader reader)
		{
			tree = reader;
			totalSize = 0;
			structureEnd = 0;
			stringsOffset = 0;
			stringsEnd = 0;
			inventory = default;
			foundRam = false;
			foundUart = false;
			foundPlic = false;
			foundTimer = false;
			foundFirmwareConfiguration = false;
			foundRtc = false;
			cpuIntcPhandle = UInt32Max;
			plicPhandle = UInt32Max;
			uartInterruptParent = UInt32Max;
			plicSupervisorIrq = UInt32Max;
			plicInterruptsExtendedOffset = 0;
			plicInterruptsExtendedLength = 0;
			poweroffRegmap = UInt32Max;
			poweroffOffset = UInt32Max;
			poweroffValue = UInt32Max;
			poweroffMask = UInt32Max;
		}

		public static bool TryParse(TReader tree, ulong maximumSize, out RISCV64PlatformInventory inventory) =>
			TryParse(tree, maximumSize, 0, out inventory);

		public static bool TryParse(TReader tree, ulong maximumSize, ulong bootHartId, out RISCV64PlatformInventory inventory)
		{
			inventory = default;
			if (maximumSize < 40 || maximumSize > 16 * 1024 * 1024 || maximumSize > uint.MaxValue || Read32(tree, 0) != Magic)
				return false;

			var totalSize = Read32(tree, 4);
			var structureOffset = Read32(tree, 8);
			var stringsOffset = Read32(tree, 12);
			var reservationOffset = Read32(tree, 16);
			var version = Read32(tree, 20);
			var lastCompatibleVersion = Read32(tree, 24);
			var firmwareBootHartId = Read32(tree, 28);
			var stringsSize = Read32(tree, 32);
			var structureSize = Read32(tree, 36);
			if (totalSize < 40 || totalSize > maximumSize || version != 17 || lastCompatibleVersion > 17 || firmwareBootHartId != bootHartId ||
				structureOffset < 40 || (structureOffset & 3) != 0 || stringsOffset < 40 || reservationOffset < 40 || (reservationOffset & 7) != 0 ||
				structureOffset >= totalSize || stringsOffset >= totalSize || reservationOffset >= totalSize || structureSize == 0 || stringsSize == 0 ||
				structureSize > totalSize - structureOffset || stringsSize > totalSize - stringsOffset)
				return false;

			var parser = new Parser<TReader>(tree)
			{
				totalSize = totalSize,
				structureEnd = structureOffset + structureSize,
				stringsOffset = stringsOffset,
				stringsEnd = stringsOffset + stringsSize,
			};
			if (!parser.TryValidateReservationMap(reservationOffset, out var reservationEnd) ||
				RangesOverlap(reservationOffset, reservationEnd, structureOffset, parser.structureEnd) ||
				RangesOverlap(reservationOffset, reservationEnd, stringsOffset, parser.stringsEnd) ||
				RangesOverlap(structureOffset, parser.structureEnd, stringsOffset, parser.stringsEnd))
				return false;

			var position = structureOffset;
			if (!parser.ParseNode(ref position, 0, 2, 2, 0, false) || !parser.TryRead32(position, parser.structureEnd, out var endToken) || endToken != End)
				return false;
			position += 4;
			if (position != parser.structureEnd || !parser.foundRam || !parser.foundUart || !parser.foundPlic || !parser.foundTimer ||
				parser.inventory.ProcessorCount != 1 || parser.inventory.BootHartId != bootHartId || parser.inventory.RamSize == 0 || parser.inventory.UartAddress == 0 ||
				parser.inventory.PlicAddress == 0 || parser.inventory.PlicSize < 0x201008 || parser.inventory.TimerFrequency < 100000 ||
				parser.inventory.MaximumInterrupt == 0 || parser.inventory.MaximumInterrupt > 255 || parser.uartSize < 6 || parser.inventory.UartInterrupt == 0 ||
				parser.inventory.UartInterrupt > parser.inventory.MaximumInterrupt || parser.cpuIntcPhandle == UInt32Max ||
				parser.plicPhandle == UInt32Max || parser.uartInterruptParent != parser.plicPhandle)
				return false;

			var priorityEnd = (ulong)parser.inventory.MaximumInterrupt * 4 + 4;
			var enableEnd = 0x2000UL + 0x80 + ((parser.inventory.MaximumInterrupt / 32 + 1) * 4);
			if (priorityEnd > parser.inventory.PlicSize || enableEnd > parser.inventory.PlicSize || parser.inventory.PlicSize < 0x201008)
				return false;
			var extendedEnd = parser.plicInterruptsExtendedOffset + parser.plicInterruptsExtendedLength;
			if (parser.plicInterruptsExtendedLength != 16 ||
				!parser.TryRead32(parser.plicInterruptsExtendedOffset, extendedEnd, out var machineParent) ||
				!parser.TryRead32(parser.plicInterruptsExtendedOffset + 4, extendedEnd, out var machineIrq) ||
				!parser.TryRead32(parser.plicInterruptsExtendedOffset + 8, extendedEnd, out var supervisorParent) ||
				!parser.TryRead32(parser.plicInterruptsExtendedOffset + 12, extendedEnd, out var supervisorIrq) ||
				machineParent != parser.cpuIntcPhandle || supervisorParent != parser.cpuIntcPhandle ||
				(machineIrq != 11 && machineIrq != UInt32Max) || supervisorIrq != 9)
				return false;
			parser.plicSupervisorIrq = supervisorIrq;
			for (var index = 0; index < (int)parser.inventory.MmioDeviceCount; index++)
			{
				var device = parser.inventory.GetMmioDevice(index);
				if (device.InterruptParent != parser.plicPhandle || device.Interrupt == 0 || device.Interrupt > parser.inventory.MaximumInterrupt)
					return false;
			}
			if (!parser.TryValidateMmioApertures())
				return false;
			if (parser.plicSupervisorIrq != 9 || parser.inventory.BootHartId != 0 ||
				parser.poweroffRegmap == UInt32Max || parser.poweroffOffset == UInt32Max || parser.poweroffValue == UInt32Max || parser.sysconAddress == 0 ||
				parser.poweroffRegmap != parser.sysconPhandle || parser.sysconSize < 4 || parser.poweroffOffset > parser.sysconSize - 4 ||
				(parser.poweroffOffset & 3) != 0 || parser.sysconAddress > ulong.MaxValue - parser.poweroffOffset ||
				parser.sysconAddress != 0x100000 || parser.poweroffOffset != 0 || parser.poweroffValue != 0x5555 || parser.poweroffMask != UInt32Max)
				return false;
			var poweroffAddress = parser.sysconAddress;

			// The supported profile is QEMU virt hart 0 with M/S contexts 0/1.
			parser.inventory.SupervisorContext = 1;
			parser.inventory.PoweroffAddress = poweroffAddress;
			parser.inventory.PoweroffOffset = parser.poweroffOffset;
			parser.inventory.PoweroffValue = parser.poweroffValue;
			parser.inventory.DeviceTreeSize = parser.totalSize;
			inventory = parser.inventory;
			return true;
		}

		private bool TryValidateMmioApertures()
		{
			if (!TryValidateAperture(inventory.UartAddress, uartSize) || !TryValidateAperture(inventory.PlicAddress, inventory.PlicSize) ||
				!TryValidateAperture(sysconAddress, sysconSize) ||
				AperturesOverlap(inventory.UartAddress, uartSize, inventory.PlicAddress, inventory.PlicSize) ||
				AperturesOverlap(inventory.UartAddress, uartSize, sysconAddress, sysconSize) ||
				AperturesOverlap(inventory.PlicAddress, inventory.PlicSize, sysconAddress, sysconSize))
				return false;
			for (var index = 0; index < (int)inventory.MmioDeviceCount; index++)
			{
				var device = inventory.GetMmioDevice(index);
				if (!TryValidateAgainstFixedApertures(device.Address, device.Size) || !TryValidateAgainstVirtioApertures(device.Address, device.Size, index))
					return false;
			}
			if (foundFirmwareConfiguration && (!TryValidateAgainstFixedApertures(inventory.FirmwareConfigurationAddress, inventory.FirmwareConfigurationSize) ||
				!TryValidateAgainstVirtioApertures(inventory.FirmwareConfigurationAddress, inventory.FirmwareConfigurationSize, (int)inventory.MmioDeviceCount) ||
				foundRtc && AperturesOverlap(inventory.FirmwareConfigurationAddress, inventory.FirmwareConfigurationSize, inventory.RtcAddress, inventory.RtcSize)))
				return false;
			if (foundRtc && (!TryValidateAgainstFixedApertures(inventory.RtcAddress, inventory.RtcSize) ||
				!TryValidateAgainstVirtioApertures(inventory.RtcAddress, inventory.RtcSize, (int)inventory.MmioDeviceCount)))
				return false;
			return true;
		}

		private bool TryValidateAgainstFixedApertures(ulong address, ulong size) =>
			TryValidateAperture(address, size) &&
			!AperturesOverlap(address, size, inventory.UartAddress, uartSize) &&
			!AperturesOverlap(address, size, inventory.PlicAddress, inventory.PlicSize) &&
			!AperturesOverlap(address, size, sysconAddress, sysconSize);

		private bool TryValidateAgainstVirtioApertures(ulong address, ulong size, int count)
		{
			for (var index = 0; index < count; index++)
			{
				var device = inventory.GetMmioDevice(index);
				if (AperturesOverlap(address, size, device.Address, device.Size))
					return false;
			}
			return true;
		}

		private static bool TryValidateAperture(ulong address, ulong size) =>
			address != 0 && size != 0 && address <= ulong.MaxValue - size;

		private static bool AperturesOverlap(ulong firstAddress, ulong firstSize, ulong secondAddress, ulong secondSize)
		{
			if (secondSize == 0)
				return false;
			if (!TryValidateAperture(firstAddress, firstSize) || !TryValidateAperture(secondAddress, secondSize))
				return true;
			return firstAddress < secondAddress + secondSize && secondAddress < firstAddress + firstSize;
		}

		private bool TryValidateReservationMap(uint offset, out uint end)
		{
			end = offset;
			while (end <= totalSize && totalSize - end >= 16)
			{
				if (!TryRead32(end, totalSize, out var addressHigh) || !TryRead32(end + 4, totalSize, out var addressLow) ||
					!TryRead32(end + 8, totalSize, out var sizeHigh) || !TryRead32(end + 12, totalSize, out var sizeLow))
					return false;
				var address = (ulong)addressHigh << 32 | addressLow;
				var size = (ulong)sizeHigh << 32 | sizeLow;
				end += 16;
				if (address == 0 && size == 0)
					return true;
				if (!TryAddReservation(address, size))
					return false;
			}
			return false;
		}

		private static bool RangesOverlap(uint firstStart, uint firstEnd, uint secondStart, uint secondEnd) =>
			firstStart < secondEnd && secondStart < firstEnd;

		private bool ParseNode(ref uint position, int depth, uint addressCells, uint sizeCells, uint inheritedInterruptParent, bool parentReservedMemory, bool parentAvailable = true)
		{
			if (depth > MaximumDepth || !TryRead32(position, structureEnd, out var beginToken) || beginToken != BeginNode)
				return false;
			position += 4;
			var name = position;
			if (!TrySkipString(position, structureEnd, out position) || !TryAlign4(position, structureEnd, out position))
				return false;
			var reservedMemoryNode = depth == 1 && StartsWith(name, structureEnd, "reserved-memory");
			var insideReservedMemory = parentReservedMemory || reservedMemoryNode;
			if (!TryGetNodeAvailability(position, out var ownNodeAvailable))
				return false;
			var nodeAvailable = parentAvailable && ownNodeAvailable;
			var nodeAddressCells = addressCells;
			var nodeSizeCells = sizeCells;
			var childAddressCells = addressCells;
			var childSizeCells = sizeCells;
			var compatibleOffset = 0u;
			var compatibleLength = 0u;
			var deviceTypeOffset = 0u;
			var regOffset = 0u;
			var regLength = 0u;
			var interruptsOffset = 0u;
			var interruptsLength = 0u;
			var interruptsExtendedOffset = 0u;
			var interruptsExtendedLength = 0u;
			var interruptParent = inheritedInterruptParent;
			var phandle = UInt32Max;
			var timebaseOffset = 0u;
			var timebaseLength = 0u;
			var ndev = 0u;
			var statusOffset = 0u;
			var dmaCoherent = false;
			var regmapOffset = 0u;
			var poweroffValueOffset = 0u;
			var poweroffOffsetOffset = 0u;

			while (position <= structureEnd && structureEnd - position >= 4)
			{
				var token = Read32(tree, position);
				position += 4;
				if (token == EndNode)
					return CompleteNode(depth, name, nodeAddressCells, nodeSizeCells, compatibleOffset, compatibleLength,
						deviceTypeOffset, regOffset, regLength, interruptsOffset, interruptsLength,
						interruptsExtendedOffset, interruptsExtendedLength, interruptParent, phandle,
						timebaseOffset, timebaseLength, ndev, statusOffset, dmaCoherent, regmapOffset, poweroffValueOffset, poweroffOffsetOffset,
						parentReservedMemory, nodeAvailable);
				if (token == Nop)
					continue;
				if (token == BeginNode)
				{
					position -= 4;
					if (!ParseNode(ref position, depth + 1, childAddressCells, childSizeCells, interruptParent, insideReservedMemory, nodeAvailable))
						return false;
					continue;
				}
				if (token != Property || position > structureEnd || structureEnd - position < 8)
					return false;
				var length = Read32(tree, position);
				var nameOffset = Read32(tree, position + 4);
				position += 8;
				if (length > structureEnd - position || nameOffset >= stringsEnd - stringsOffset)
					return false;
				var propertyNameOffset = stringsOffset + nameOffset;
				if (!TrySkipString(propertyNameOffset, stringsEnd, out var propertyNameEnd))
					return false;
				if (StringEquals(propertyNameOffset, propertyNameEnd, "#address-cells") && length == 4)
					childAddressCells = Read32(tree, position);
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "#size-cells") && length == 4)
					childSizeCells = Read32(tree, position);
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "compatible"))
				{
					compatibleOffset = position;
					compatibleLength = length;
				}
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "device_type"))
					deviceTypeOffset = position;
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "reg"))
				{
					regOffset = position;
					regLength = length;
				}
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "interrupts"))
				{
					interruptsOffset = position;
					interruptsLength = length;
				}
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "interrupts-extended"))
				{
					interruptsExtendedOffset = position;
					interruptsExtendedLength = length;
				}
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "interrupt-parent") && length == 4)
					interruptParent = Read32(tree, position);
				else if ((StringEquals(propertyNameOffset, propertyNameEnd, "phandle") || StringEquals(propertyNameOffset, propertyNameEnd, "linux,phandle")) && length == 4)
					phandle = Read32(tree, position);
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "timebase-frequency"))
				{
					timebaseOffset = position;
					timebaseLength = length;
				}
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "riscv,ndev") && length == 4)
					ndev = Read32(tree, position);
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "dma-coherent") && length == 0)
					dmaCoherent = true;
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "status"))
				{
					statusOffset = position;
					if (TryGetPropertyEnd(position, out var currentStatusEnd) &&
						!StringEquals(position, currentStatusEnd, "okay") && !StringEquals(position, currentStatusEnd, "ok"))
						nodeAvailable = false;
				}
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "regmap") && length == 4)
					regmapOffset = position;
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "value") && length == 4)
					poweroffValueOffset = position;
				else if (StringEquals(propertyNameOffset, propertyNameEnd, "offset") && length == 4)
					poweroffOffsetOffset = position;
				else if (nodeAvailable && StringEquals(propertyNameOffset, propertyNameEnd, "mask") && length == 4)
					poweroffMask = Read32(tree, position);
				if (length > uint.MaxValue - 3 || !TryAlign4(position + length, structureEnd, out position))
					return false;
			}
			return false;
		}

		private bool CompleteNode(int depth, uint name, uint addressCells, uint sizeCells, uint compatibleOffset, uint compatibleLength,
			uint deviceTypeOffset, uint regOffset, uint regLength, uint interruptsOffset, uint interruptsLength,
			uint interruptsExtendedOffset, uint interruptsExtendedLength, uint interruptParent, uint phandle,
			uint timebaseOffset, uint timebaseLength, uint ndev, uint statusOffset, bool dmaCoherent, uint regmapOffset,
			uint poweroffValueOffset, uint poweroffOffsetOffset, bool parentReservedMemory, bool nodeAvailable)
		{
			if (statusOffset != 0 && !TryGetPropertyEnd(statusOffset, out _))
				return false;
			if (!nodeAvailable)
				return true;
			if (parentReservedMemory && depth == 2)
			{
				if (!TryReadReg(regOffset, regLength, addressCells, sizeCells, out var reservedAddress, out var reservedSize))
					return false;
				if (!TryAddReservation(reservedAddress, reservedSize))
					return false;
			}
			if (timebaseOffset != 0)
			{
				if (foundTimer || timebaseLength is not (4 or 8) || !TryReadCells(timebaseOffset, timebaseLength / 4, timebaseOffset + timebaseLength, out var frequency))
					return false;
				inventory.TimerFrequency = frequency;
				foundTimer = frequency != 0;
			}
			if (deviceTypeOffset != 0)
			{
				if (!TryGetPropertyEnd(deviceTypeOffset, out var deviceTypeEnd))
					return false;
				if (StringEquals(deviceTypeOffset, deviceTypeEnd, "cpu"))
				{
					inventory.ProcessorCount++;
					if (inventory.ProcessorCount == 1)
						inventory.BootHartId = regLength == 4 && TryRead32(regOffset, regOffset + 4, out var hartId) ? hartId : UInt32Max;
				}
			}
			if (Contains(compatibleOffset, compatibleLength, "riscv,cpu-intc"))
			{
				if (cpuIntcPhandle != UInt32Max || phandle == UInt32Max)
					return false;
				cpuIntcPhandle = phandle;
			}
			if (depth == 1 && StartsWith(name, structureEnd, "memory@"))
			{
				if (foundRam || !TryReadReg(regOffset, regLength, addressCells, sizeCells, out var address, out var size) || size == 0)
					return false;
				inventory.RamAddress = address;
				inventory.RamSize = size;
				foundRam = true;
			}
			if (Contains(compatibleOffset, compatibleLength, "sifive,plic-1.0.0") || Contains(compatibleOffset, compatibleLength, "riscv,plic0"))
			{
				if (foundPlic || phandle == UInt32Max || !TryReadReg(regOffset, regLength, addressCells, sizeCells, out var address, out var size))
					return false;
				plicPhandle = phandle;
				inventory.PlicAddress = address;
				inventory.PlicSize = size;
				inventory.MaximumInterrupt = ndev;
				foundPlic = true;
				plicInterruptsExtendedOffset = interruptsExtendedOffset;
				plicInterruptsExtendedLength = interruptsExtendedLength;
				if (interruptsExtendedOffset != 0 && interruptsExtendedLength % 8 != 0)
					return false;
			}
			if (Contains(compatibleOffset, compatibleLength, "ns16550a") || Contains(compatibleOffset, compatibleLength, "ns16550"))
			{
				if (foundUart || !TryReadReg(regOffset, regLength, addressCells, sizeCells, out var address, out uartSize) ||
					interruptsLength != 4 || !TryRead32(interruptsOffset, interruptsOffset + 4, out var uartInterrupt))
					return false;
				inventory.UartAddress = address;
				inventory.UartInterrupt = uartInterrupt;
				uartInterruptParent = interruptParent;
				foundUart = true;
			}
			if (Contains(compatibleOffset, compatibleLength, "qemu,fw-cfg-mmio"))
			{
				if (foundFirmwareConfiguration || !dmaCoherent ||
					!TryReadReg(regOffset, regLength, addressCells, sizeCells, out var address, out var size) || size < 0x18)
					return false;
				inventory.FirmwareConfigurationAddress = address;
				inventory.FirmwareConfigurationSize = size;
				inventory.FirmwareConfigurationDmaCoherent = true;
				foundFirmwareConfiguration = true;
			}
			if (Contains(compatibleOffset, compatibleLength, "google,goldfish-rtc"))
			{
				if (foundRtc || !TryReadReg(regOffset, regLength, addressCells, sizeCells, out var address, out var size) || size < 8)
					return false;
				inventory.RtcAddress = address;
				inventory.RtcSize = size;
				foundRtc = true;
			}
			if (Contains(compatibleOffset, compatibleLength, "virtio,mmio"))
			{
				if (!TryReadReg(regOffset, regLength, addressCells, sizeCells, out var address, out var size) ||
					address == 0 || size < 0x104 || (address & 3) != 0 || interruptsLength != 4 || interruptParent == UInt32Max ||
					!TryRead32(interruptsOffset, interruptsOffset + 4, out var interrupt) ||
					!TryAddMmioDevice(new RISCV64MmioDevice { Address = address, Size = size, Interrupt = interrupt, InterruptParent = interruptParent }))
					return false;
			}
			if (Contains(compatibleOffset, compatibleLength, "syscon") && phandle != UInt32Max)
			{
				if (sysconPhandle != UInt32Max || !TryReadReg(regOffset, regLength, addressCells, sizeCells, out var address, out var size))
					return false;
				sysconPhandle = phandle;
				sysconAddress = address;
				sysconSize = size;
			}
			if (Contains(compatibleOffset, compatibleLength, "syscon-poweroff"))
			{
				if (poweroffRegmap != UInt32Max || regmapOffset == 0 || poweroffValueOffset == 0 || poweroffOffsetOffset == 0 ||
					!TryRead32(regmapOffset, regmapOffset + 4, out poweroffRegmap) ||
					!TryRead32(poweroffValueOffset, poweroffValueOffset + 4, out poweroffValue) ||
					!TryRead32(poweroffOffsetOffset, poweroffOffsetOffset + 4, out poweroffOffset))
					return false;
			}
			return true;
		}

		private bool TryAddMmioDevice(RISCV64MmioDevice device)
		{
			for (var index = 0; index < (int)inventory.MmioDeviceCount; index++)
			{
				var existing = inventory.GetMmioDevice(index);
				if (device.Address < existing.Address + existing.Size && existing.Address < device.Address + device.Size ||
					device.Interrupt == existing.Interrupt && device.InterruptParent == existing.InterruptParent)
					return false;
			}
			if (inventory.MmioDeviceCount >= RISCV64PlatformInventory.MaximumMmioDeviceCount)
				return false;
			inventory.SetMmioDevice((int)inventory.MmioDeviceCount, device);
			return true;
		}

		private bool TryAddReservation(ulong address, ulong size)
		{
			if (size == 0 || address > ulong.MaxValue - size)
				return false;
			for (var index = 0; index < (int)inventory.ReservationCount; index++)
			{
				var existing = inventory.GetReservation(index);
				if (existing.Address == address && existing.Size == size)
					return true;
				if (address < existing.Address + existing.Size && existing.Address < address + size)
					return false;
			}
			if (inventory.ReservationCount >= RISCV64PlatformInventory.MaximumReservationCount)
				return false;
			inventory.SetReservation((int)inventory.ReservationCount, new RISCV64MemoryReservation { Address = address, Size = size });
			return true;
		}

		private bool TryGetNodeAvailability(uint position, out bool available)
		{
			available = true;
			var depth = 0;
			while (position <= structureEnd && structureEnd - position >= 4)
			{
				var token = Read32(tree, position);
				position += 4;
				if (token == EndNode)
				{
					if (depth == 0)
						return true;
					depth--;
					continue;
				}
				if (token == Nop)
					continue;
				if (token == BeginNode)
				{
					depth++;
					if (!TrySkipString(position, structureEnd, out position) || !TryAlign4(position, structureEnd, out position))
						return false;
					continue;
				}
				if (token != Property || position > structureEnd || structureEnd - position < 8)
					return false;
				var length = Read32(tree, position);
				var nameOffset = Read32(tree, position + 4);
				position += 8;
				if (length > structureEnd - position || nameOffset >= stringsEnd - stringsOffset)
					return false;
				var propertyNameOffset = stringsOffset + nameOffset;
				if (!TrySkipString(propertyNameOffset, stringsEnd, out var propertyNameEnd))
					return false;
				if (depth == 0 && StringEquals(propertyNameOffset, propertyNameEnd, "status"))
				{
					if (!TryGetPropertyEnd(position, out var statusEnd) || statusEnd - position != length)
						return false;
					available = StringEquals(position, statusEnd, "okay") || StringEquals(position, statusEnd, "ok");
				}
				if (length > uint.MaxValue - 3 || !TryAlign4(position + length, structureEnd, out position))
					return false;
			}
			return false;
		}

		private bool TryGetPropertyEnd(uint offset, out uint end)
		{
			end = offset;
			if (offset < 12 || offset > structureEnd || structureEnd - offset < 4)
				return false;
			var header = offset - 12;
			if (!TryRead32(header, structureEnd, out var token) || token != Property)
				return false;
			var length = Read32(tree, header + 4);
			if (length > structureEnd - offset)
				return false;
			end = offset + length;
			return true;
		}

		private bool TryReadReg(uint offset, uint length, uint addressCells, uint sizeCells, out ulong address, out ulong size)
		{
			address = 0;
			size = 0;
			if (offset == 0 || addressCells is 0 or > 2 || sizeCells > 2 || addressCells > 4 - sizeCells)
				return false;
			var cells = addressCells + sizeCells;
			if (cells == 0 || length != cells * 4 || !TryGetPropertyEnd(offset, out var end) || end - offset != length ||
				!TryReadCells(offset, addressCells, end, out address) || !TryReadCells(offset + addressCells * 4, sizeCells, end, out size))
				return false;
			return address <= ulong.MaxValue - size;
		}

		private bool TryReadCells(uint offset, uint count, uint end, out ulong value)
		{
			value = 0;
			if (count > 2 || offset > end || end - offset < count * 4)
				return false;
			for (var index = 0u; index < count; index++)
			{
				if (!TryRead32(offset + index * 4, end, out var cell))
					return false;
				value = (value << 32) | cell;
			}
			return true;
		}

		internal static uint Read32(TReader tree, uint offset) =>
			(uint)(((ulong)tree.Read8(offset) << 24 | (ulong)tree.Read8(offset + 1) << 16 |
				(ulong)tree.Read8(offset + 2) << 8 | tree.Read8(offset + 3)) & uint.MaxValue);

		private uint Read32(uint offset) => Read32(tree, offset);

		private bool TryRead32(uint offset, uint end, out uint value)
		{
			value = 0;
			if (offset > end || end > totalSize || end - offset < 4)
				return false;
			value = Read32(offset);
			return true;
		}

		private static bool TryAlign4(uint value, uint end, out uint aligned)
		{
			aligned = 0;
			if (value > uint.MaxValue - 3)
				return false;
			aligned = (value + 3) & ~3u;
			return aligned >= value && aligned <= end;
		}

		private bool TrySkipString(uint offset, uint end, out uint next)
		{
			next = 0;
			if (offset > end || end > totalSize)
				return false;
			while (offset < end)
			{
				if (tree.Read8(offset++) == 0)
				{
					next = offset;
					return true;
				}
			}
			return false;
		}

		private bool StringEquals(uint offset, uint end, string expected)
		{
			if (offset > end || end > totalSize || (uint)expected.Length >= end - offset)
				return false;
			for (var index = 0; index < expected.Length; index++)
				if (tree.Read8(offset + (uint)index) != (byte)expected[index])
					return false;
			return tree.Read8(offset + (uint)expected.Length) == 0;
		}

		private bool StartsWith(uint offset, uint end, string expected)
		{
			if (offset > end || end > totalSize || (uint)expected.Length > end - offset)
				return false;
			for (var index = 0; index < expected.Length; index++)
				if (tree.Read8(offset + (uint)index) != (byte)expected[index])
					return false;
			return true;
		}

		private bool Contains(uint offset, uint length, string expected)
		{
			if (offset == 0 || length > structureEnd - offset)
				return false;
			var end = offset + length;
			var position = offset;
			while (position < end)
			{
				var start = position;
				if (!TrySkipString(position, end, out position))
					return false;
				if (position - start == (uint)expected.Length + 1 && StringEquals(start, position, expected))
					return true;
			}
			return false;
		}
	}
}
