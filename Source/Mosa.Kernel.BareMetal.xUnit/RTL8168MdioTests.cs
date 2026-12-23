// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.PCI.Realtek;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class RTL8168MdioTests
{
	[Fact]
	public void ReadWaitsForCompletionAndSettlesBeforeReturningData()
	{
		var access = new FakeAccess();
		access.Status.Enqueue(0);
		access.Status.Enqueue(0x80001234);
		var mdio = new RTL8168Mdio(access);

		Assert.True(mdio.TryRead(7, out var value));
		Assert.Equal((ushort)0x1234, value);
		Assert.Equal(new uint[] { 0x00070000 }, access.Writes);
		Assert.Equal(new uint[] { 25, 20 }, access.Delays);
	}

	[Fact]
	public void WriteWaitsUntilBusyClearsAndSettles()
	{
		var access = new FakeAccess();
		access.Status.Enqueue(0x80000000);
		access.Status.Enqueue(0);
		var mdio = new RTL8168Mdio(access);

		Assert.True(mdio.TryWrite(31, 0xABCD));
		Assert.Equal(new uint[] { 0x801FABCD }, access.Writes);
		Assert.Equal(new uint[] { 25, 20 }, access.Delays);
	}

	[Fact]
	public void TimeoutBlocksSubsequentTransactions()
	{
		var access = new FakeAccess { DefaultStatus = 0x80000000 };
		var mdio = new RTL8168Mdio(access);

		Assert.False(mdio.TryWrite(0, 1));
		Assert.Equal(100, access.Delays.Count);
		Assert.False(mdio.TryRead(1, out _));
		Assert.Single(access.Writes);
	}

	[Fact]
	public void DelayFailureBlocksSubsequentTransactions()
	{
		var access = new FakeAccess { DelaySucceeds = false, DefaultStatus = 0x80001234 };
		var mdio = new RTL8168Mdio(access);

		Assert.False(mdio.TryRead(0, out var value));
		Assert.Equal((ushort)0, value);
		Assert.False(mdio.TryWrite(1, 0));
		Assert.Single(access.Writes);
	}

	[Fact]
	public void FailedMmioReadIsNotReportedAsValidPhyData()
	{
		var access = new FakeAccess { DefaultStatus = uint.MaxValue };
		var mdio = new RTL8168Mdio(access);
		Assert.False(mdio.TryRead(0, out var value));
		Assert.Equal((ushort)0, value);
		Assert.False(mdio.TryWrite(0, 0));
		Assert.Single(access.Writes);
	}

	[Fact]
	public void InvalidRegisterDoesNotTouchHardware()
	{
		var access = new FakeAccess();
		var mdio = new RTL8168Mdio(access);
		Assert.False(mdio.TryRead(32, out _));
		Assert.False(mdio.TryWrite(32, 1));
		Assert.Empty(access.Writes);
	}

	private sealed class FakeAccess : IRTL8168MdioAccess
	{
		public readonly Queue<uint> Status = new();
		public readonly List<uint> Writes = new();
		public readonly List<uint> Delays = new();
		public uint DefaultStatus;
		public bool DelaySucceeds = true;

		public uint ReadPhyAccess() => Status.Count == 0 ? DefaultStatus : Status.Dequeue();
		public void WritePhyAccess(uint value) => Writes.Add(value);
		public bool DelayMicroseconds(uint microseconds)
		{
			Delays.Add(microseconds);
			return DelaySucceeds;
		}
	}
}
