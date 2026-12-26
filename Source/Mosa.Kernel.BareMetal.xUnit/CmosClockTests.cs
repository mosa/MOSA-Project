// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.Intel;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class CmosClockTests
{
	private sealed class Reader : ICmosReader
	{
		internal readonly byte[] Registers = new byte[128];
		internal int Reads;
		internal bool ChangingSeconds;
		internal bool ChangeOnce;
		private byte second;

		public byte Read(byte index)
		{
			Reads++;
			if (index == 0 && ChangingSeconds)
				return second++;

			if (index == 0 && ChangeOnce && second++ == 0)
				return 0x44;

			return Registers[index];
		}
	}

	private static Reader CreateReader(byte mode)
	{
		var reader = new Reader();
		reader.Registers[0x0B] = mode;
		reader.Registers[0x0D] = 0x80;
		reader.Registers[0x00] = 0x45;
		reader.Registers[0x02] = 0x30;
		reader.Registers[0x04] = 0x11;
		reader.Registers[0x07] = 0x25;
		reader.Registers[0x08] = 0x12;
		reader.Registers[0x09] = 0x26;
		return reader;
	}

	[Fact]
	public void ReadsStableBcdClock()
	{
		var reader = CreateReader(0x02);

		Assert.True(CmosClock.TryRead(reader, out var clock));
		Assert.Equal(45, clock.Second);
		Assert.Equal(30, clock.Minute);
		Assert.Equal(11, clock.Hour);
		Assert.Equal(25, clock.Day);
		Assert.Equal(12, clock.Month);
		Assert.Equal(26, clock.Year);
	}

	[Theory]
	[InlineData(12, 0)]
	[InlineData(0x8C, 12)]
	[InlineData(1, 1)]
	[InlineData(0x81, 13)]
	public void NormalizesBinaryTwelveHourClock(byte hour, byte expected)
	{
		var reader = CreateReader(0x04);
		reader.Registers[0x00] = 45;
		reader.Registers[0x02] = 30;
		reader.Registers[0x04] = hour;
		reader.Registers[0x07] = 25;
		reader.Registers[0x08] = 12;
		reader.Registers[0x09] = 26;

		Assert.True(CmosClock.TryRead(reader, out var clock));
		Assert.Equal(expected, clock.Hour);
	}

	[Theory]
	[InlineData(0x12, 0)]
	[InlineData(0x92, 12)]
	[InlineData(0x91, 23)]
	public void NormalizesBcdTwelveHourClock(byte hour, byte expected)
	{
		var reader = CreateReader(0);
		reader.Registers[0x04] = hour;

		Assert.True(CmosClock.TryRead(reader, out var clock));
		Assert.Equal(expected, clock.Hour);
	}

	[Fact]
	public void RetriesAfterClockChanges()
	{
		var reader = CreateReader(0x02);
		reader.ChangeOnce = true;

		Assert.True(CmosClock.TryRead(reader, out var clock));
		Assert.Equal(45, clock.Second);
		Assert.True(reader.Reads > 21);
	}

	[Fact]
	public void RejectsImpossibleCalendarDate()
	{
		var reader = CreateReader(0x02);
		reader.Registers[0x07] = 0x30;
		reader.Registers[0x08] = 0x02;

		Assert.False(CmosClock.TryRead(reader, out _));
	}

	[Theory]
	[InlineData(0x00, 0x6A)]
	[InlineData(0x02, 0x60)]
	[InlineData(0x04, 0x24)]
	[InlineData(0x07, 0)]
	[InlineData(0x08, 0x13)]
	[InlineData(0x09, 0xFA)]
	public void RejectsInvalidValues(byte index, byte value)
	{
		var reader = CreateReader(0x02);
		reader.Registers[index] = value;

		Assert.False(CmosClock.TryRead(reader, out _));
		Assert.InRange(reader.Reads, 1, 200);
	}

	[Fact]
	public void RejectsInvalidBatteryAndStuckUpdateWithoutHanging()
	{
		var reader = CreateReader(0x02);
		reader.Registers[0x0D] = 0;
		Assert.False(CmosClock.TryRead(reader, out _));
		Assert.Equal(8, reader.Reads);

		reader.Registers[0x0D] = 0x80;
		reader.Registers[0x0A] = 0x80;
		reader.Reads = 0;
		Assert.False(CmosClock.TryRead(reader, out _));
		Assert.Equal(16, reader.Reads);
	}

	[Fact]
	public void RejectsChangingSnapshotsWithoutHanging()
	{
		var reader = CreateReader(0x02);
		reader.ChangingSeconds = true;

		Assert.False(CmosClock.TryRead(reader, out _));
		Assert.InRange(reader.Reads, 1, 200);
	}
}
