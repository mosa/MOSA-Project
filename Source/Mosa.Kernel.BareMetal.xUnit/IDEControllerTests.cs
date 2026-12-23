// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ISA;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class IDEControllerTests
{
	private static IDEController CreateController(AtaPorts ports)
	{
		var controller = new IDEController { Device = new Device { Resources = new HardwareResources { Ports = ports } } };
		controller.Initialize();
		controller.Probe();
		Assert.Equal(DeviceStatus.Available, controller.Device.Status);
		controller.Start();
		return controller;
	}

	[Theory]
	[InlineData(512)]
	[InlineData(4096)]
	public void TransfersEntireAdvertisedSectorAndFlushesWrites(int sectorSize)
	{
		var ports = new AtaPorts(sectorSize);
		var controller = CreateController(ports);
		Assert.Equal((uint)sectorSize, controller.GetSectorSize(0));
		Assert.True(controller.Open(0));
		Assert.False(controller.Open(1));
		Assert.Contains(((byte)1, (ushort)0, (byte)2), ports.Writes);

		var input = Enumerable.Range(0, sectorSize * 2).Select(i => (byte)i).ToArray();
		Assert.True(controller.WriteBlock(0, 7, 2, input));
		Assert.Equal(sectorSize, ports.DataWordsWritten.Count);
		Assert.Equal(new byte[] { 0x34, 0xEA, 0x34, 0xEA }, ports.Commands.TakeLast(4));
		for (var index = 0; index < ports.DataWordsWritten.Count; index++)
			Assert.Equal((ushort)(input[index * 2] | input[index * 2 + 1] << 8), ports.DataWordsWritten[index]);

		var output = new byte[sectorSize];
		Assert.True(controller.ReadBlock(0, 7, 1, output));
		Assert.Equal(Enumerable.Range(0, sectorSize).Select(i => (byte)i), output);
	}

	[Fact]
	public void ProgramsAllLba48AddressBytesAndSecondDrive()
	{
		var ports = new AtaPorts(512) { SecondDrivePresent = true };
		var controller = CreateController(ports);
		const ulong address = 0x123456789AB;
		ports.Writes.Clear();
		Assert.True(controller.ReadBlock(1, address, 1, new byte[512]));
		Assert.Equal(new (byte, ushort, byte)[]
		{
			(0, 6, 0x50), (0, 1, 0), (0, 2, 0), (0, 3, 0x45), (0, 4, 0x23), (0, 5, 0x01),
			(0, 1, 0), (0, 2, 1), (0, 3, 0xAB), (0, 4, 0x89), (0, 5, 0x67), (0, 7, 0x24)
		}, ports.Writes);
	}

	[Theory]
	[InlineData(512)]
	[InlineData(4096)]
	public void InvalidCommandSetValidityFallsBackToLba28(int sectorSize)
	{
		var ports = new AtaPorts(sectorSize) { CommandSet = 0x3400 };
		var controller = CreateController(ports);
		ports.Writes.Clear();
		var data = new byte[sectorSize];
		Assert.True(controller.ReadBlock(0, 0x0ABCDEF0, 1, data));
		Assert.Equal(new (byte, ushort, byte)[]
		{
			(0, 6, 0xEA), (0, 1, 0), (0, 2, 1), (0, 5, 0xBC), (0, 4, 0xDE), (0, 3, 0xF0), (0, 7, 0x20)
		}, ports.Writes);
		Assert.Equal(Enumerable.Range(0, sectorSize).Select(i => (byte)i), data);
		Assert.False(controller.ReadBlock(0, 1UL << 28, 1, data));
	}

	[Theory]
	[InlineData(0x40)]
	[InlineData(0x41)]
	[InlineData(0x60)]
	[InlineData(0x80)]
	[InlineData(0xFF)]
	public void FailsOnErrorFaultAbsentOrDataRequestTimeout(byte status)
	{
		var ports = new AtaPorts(512);
		var controller = CreateController(ports);
		ports.TransferStatus = status;
		Assert.False(controller.ReadBlock(0, 0, 1, new byte[512]));
		Assert.Empty(ports.DataWordsWritten);
	}

	[Fact]
	public void RejectsInvalidRequestsAndSurfacesFlushErrors()
	{
		var ports = new AtaPorts(512) { FlushFails = true };
		var controller = CreateController(ports);
		var commandCount = ports.Commands.Count;
		Assert.False(controller.ReadBlock(2, 0, 1, new byte[512]));
		Assert.False(controller.ReadBlock(0, 0, 1, new byte[511]));
		Assert.False(controller.ReadBlock(0, controller.GetTotalSectors(0), 1, new byte[512]));
		Assert.False(controller.ReadBlock(0, ulong.MaxValue, 2, new byte[1024]));
		Assert.Equal(commandCount, ports.Commands.Count);
		Assert.False(controller.WriteBlock(0, 0, 1, new byte[512]));
		Assert.Equal(0xEA, ports.Commands.Last());
	}

	[Fact]
	public void RejectsMalformedLongSectorIdentification()
	{
		var ports = new AtaPorts(4096) { AdvertisedWords = 256 };
		var controller = CreateController(ports);
		Assert.False(controller.Open(0));
		Assert.Equal(0u, controller.GetSectorSize(0));
	}

	[Fact]
	public void RejectsIdentifyCompletionError()
	{
		var ports = new AtaPorts(512) { IdentifyCompletionStatus = 0x41 };
		var controller = CreateController(ports);
		Assert.False(controller.Open(0));
	}

	[Fact]
	public void WaitsForDrqToClearAfterDataAndUsesAlternateStatusDelays()
	{
		var ports = new AtaPorts(512);
		var controller = CreateController(ports);
		ports.PostDataDrqPolls = 3;
		var before = ports.AlternateStatusReads;
		Assert.True(controller.WriteBlock(0, 0, 1, new byte[512]));
		Assert.Equal(3, ports.PostDataDrqReads);
		Assert.True(ports.AlternateStatusReads - before >= 16);
	}

	[Fact]
	public void FailsWithoutFlushingWhenDrqNeverClears()
	{
		var ports = new AtaPorts(512);
		var controller = CreateController(ports);
		ports.PostDataDrqPolls = 1_000_001;
		Assert.False(controller.WriteBlock(0, 0, 1, new byte[512]));
		Assert.Equal(1_000_000, ports.PostDataDrqReads);
		Assert.Equal(0x34, ports.Commands.Last());
	}

	private sealed class AtaPorts(int sectorSize) : IFakeIOPorts
	{
		private readonly byte[] registers = new byte[8];
		private readonly ushort[] identify = new ushort[256];
		private byte selectedDrive;
		private byte command;
		private int wordIndex;
		private byte status = 0x40;
		public bool SecondDrivePresent;
		public ushort CommandSet = 0x7400;
		public uint? AdvertisedWords;
		public byte TransferStatus = 0x48;
		public byte IdentifyCompletionStatus = 0x40;
		public bool FlushFails;
		public int PostDataDrqPolls;
		public int PostDataDrqReads;
		public int AlternateStatusReads;
		public readonly List<(byte Region, ushort Offset, byte Value)> Writes = new();
		public readonly List<byte> Commands = new();
		public readonly List<ushort> DataWordsWritten = new();

		public byte Read8(byte region, ushort offset)
		{
			if (region == 1)
			{
				AlternateStatusReads++;
				return status;
			}
			if (offset == 7)
			{
				if (status == 0x40 && command != 0xEC && wordIndex == sectorSize / 2 && PostDataDrqPolls > 0)
				{
					PostDataDrqPolls--;
					PostDataDrqReads++;
					return 0x48;
				}
				return status;
			}
			return registers[offset];
		}

		public ushort Read16(byte region, ushort offset)
		{
			Assert.Equal((byte)0, region);
			Assert.Equal((ushort)0, offset);
			ushort value;
			if (command == 0xEC)
				value = identify[wordIndex];
			else
				value = (ushort)((byte)(wordIndex * 2) | (byte)(wordIndex * 2 + 1) << 8);
			wordIndex++;
			if (wordIndex == (command == 0xEC ? 256 : sectorSize / 2))
				status = command == 0xEC ? IdentifyCompletionStatus : (byte)0x40;
			return value;
		}

		public void Write8(byte region, ushort offset, byte value)
		{
			Writes.Add((region, offset, value));
			if (region != 0)
				return;
			registers[offset] = value;
			if (offset == 6)
				selectedDrive = (byte)((value >> 4) & 1);
			if (offset != 7)
				return;
			command = value;
			Commands.Add(value);
			wordIndex = 0;
			if (value == 0xEC)
			{
				Array.Clear(identify);
				identify[49] = 0x0200;
				identify[60] = 0xFFFF;
				identify[61] = 0x0FFF;
				identify[83] = CommandSet;
				identify[100] = 0xFFFF;
				identify[101] = 0xFFFF;
				identify[102] = 0x0FFF;
				if (sectorSize > 512)
				{
					identify[106] = 0x5000;
					var words = AdvertisedWords ?? (uint)(sectorSize / 2);
					identify[117] = (ushort)words;
					identify[118] = (ushort)(words >> 16);
				}
				status = selectedDrive == 0 || SecondDrivePresent ? (byte)0x48 : (byte)0;
			}
			else if (value == 0xE7 || value == 0xEA)
				status = FlushFails ? (byte)0x41 : (byte)0x40;
			else
				status = TransferStatus;
		}

		public void Write16(byte region, ushort offset, ushort value)
		{
			Assert.Equal((byte)0, region);
			Assert.Equal((ushort)0, offset);
			DataWordsWritten.Add(value);
			wordIndex++;
			if (wordIndex == sectorSize / 2)
				status = 0x40;
		}
	}
}
