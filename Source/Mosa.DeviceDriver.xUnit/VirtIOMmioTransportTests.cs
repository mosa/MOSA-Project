// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOMmioTransportTests
{
	[Fact]
	public void TryCreateValidatesIdentity()
	{
		var registers = new FakeVirtIOMmioRegisters();

		Assert.True(VirtIOMmioTransport.TryCreate(registers, out var transport, out var error));

		Assert.Null(error);
		Assert.Equal(2u, transport.DeviceID);
		Assert.Equal(0x1AF4u, transport.VendorID);
	}

	[Fact]
	public void PlaceholderDeviceIsIgnoredWithoutError()
	{
		var registers = new FakeVirtIOMmioRegisters();
		registers.SetDeviceID(0);

		Assert.False(VirtIOMmioTransport.TryCreate(registers, out var transport, out var error));
		Assert.Null(transport);
		Assert.Null(error);
	}

	[Fact]
	public void FeatureSelectorsAddressIndependentWords()
	{
		var registers = new FakeVirtIOMmioRegisters();
		var transport = Create(registers);

		Assert.Equal(0x20u, transport.ReadDeviceFeatures(0));
		Assert.Equal(1u, transport.ReadDeviceFeatures(1));
		transport.WriteDriverFeatures(1, 0x9);

		Assert.Contains(VirtIOMmioRegisters.DriverFeaturesSelect, registers.Writes);
		Assert.Contains(VirtIOMmioRegisters.DriverFeatures, registers.Writes);
		Assert.Equal(9u, registers.GetWrittenValue(VirtIOMmioRegisters.DriverFeatures));
	}

	[Fact]
	public void QueueConfigurationWritesSeparateLowAndHighAddresses()
	{
		var registers = new FakeVirtIOMmioRegisters();
		var transport = Create(registers);
		var addresses = new VirtIOQueueAddresses(0x100000010, 0x200000020, 0x300000040);

		Assert.True(transport.TryGetQueue(0, out var maximum, out var ready));
		Assert.Equal(8u, maximum);
		Assert.False(ready);
		transport.ConfigureQueue(0, 8, addresses);
		transport.SetQueueReady(0, true);

		Assert.Equal(0x10u, registers.GetWrittenValue(VirtIOMmioRegisters.QueueDescriptorLow));
		Assert.Equal(1u, registers.GetWrittenValue(VirtIOMmioRegisters.QueueDescriptorHigh));
		Assert.Equal(0x20u, registers.GetWrittenValue(VirtIOMmioRegisters.QueueDriverLow));
		Assert.Equal(2u, registers.GetWrittenValue(VirtIOMmioRegisters.QueueDriverHigh));
		Assert.Equal(0x40u, registers.GetWrittenValue(VirtIOMmioRegisters.QueueDeviceLow));
		Assert.Equal(3u, registers.GetWrittenValue(VirtIOMmioRegisters.QueueDeviceHigh));
		Assert.True(transport.TryGetQueue(0, out _, out ready));
		Assert.True(ready);
	}

	[Fact]
	public void MissingQueueIsReportedWithoutConfiguration()
	{
		var transport = Create(new FakeVirtIOMmioRegisters());

		Assert.False(transport.TryGetQueue(1, out var maximum, out _));
		Assert.Equal(0u, maximum);
	}

	[Fact]
	public void BaselineNotificationWritesQueueIndex()
	{
		var registers = new FakeVirtIOMmioRegisters();
		var transport = Create(registers);

		transport.Notify(3, 0);

		Assert.Equal(3u, registers.GetWrittenValue(VirtIOMmioRegisters.QueueNotify));
		Assert.Throws<NotSupportedException>(() => transport.Notify(3, 1));
	}

	[Fact]
	public void ConfigurationReadsUseNaturalWidthAndBounds()
	{
		var registers = new FakeVirtIOMmioRegisters();
		registers.SetConfig(0, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
		var transport = Create(registers);

		Assert.Equal(0x0403u, transport.ReadConfig16(2));
		Assert.Equal(0x08070605u, transport.ReadConfig32(4));
		Assert.Equal(0x0807060504030201ul, transport.ReadConfig64(0));
		Assert.Throws<ArgumentException>(() => transport.ReadConfig16(1));
		Assert.Throws<ArgumentOutOfRangeException>(() => transport.ReadConfig32(0x1FFC));
		Assert.Equal(4u, registers.LastConfigWidth);
	}

	[Fact]
	public void ConfigurationWritesUseNaturalWidthAndBounds()
	{
		var registers = new FakeVirtIOMmioRegisters();
		var transport = Create(registers);

		transport.WriteConfig8(0, 0x11);
		transport.WriteConfig16(2, 0x3322);
		transport.WriteConfig32(4, 0x77665544);

		Assert.Equal(0x11u, transport.ReadConfig8(0));
		Assert.Equal(0x3322u, transport.ReadConfig16(2));
		Assert.Equal(0x77665544u, transport.ReadConfig32(4));
		Assert.Throws<ArgumentException>(() => transport.WriteConfig16(1, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => transport.WriteConfig32(0x1FFC, 0));
	}

	[Fact]
	public void GenerationCheckedConfigurationRetries()
	{
		var registers = new FakeVirtIOMmioRegisters();
		registers.SetConfig(0, new byte[] { 1, 0, 0, 0, 2, 0, 0, 0 });
		var transport = Create(registers);
		registers.GenerationReadsBeforeStable = 2;

		Assert.True(VirtIOConfiguration.TryReadUInt64(transport, 0, out var value));

		Assert.Equal(0x0000000200000001ul, value);
		Assert.Equal(4, registers.GenerationReadCount);
	}

	[Fact]
	public void GenerationCheckedConfigurationRejectsOffsetOverflow()
	{
		var transport = Create(new FakeVirtIOMmioRegisters());

		Assert.Throws<ArgumentOutOfRangeException>(() => VirtIOConfiguration.TryReadUInt64(transport, uint.MaxValue - 3, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => VirtIOConfiguration.TryReadBytes(transport, uint.MaxValue, new byte[2]));
		Assert.True(VirtIOConfiguration.TryReadBytes(transport, uint.MaxValue, new byte[0]));
	}

	[Fact]
	public void InterruptAckRejectsUndefinedBits()
	{
		var transport = Create(new FakeVirtIOMmioRegisters());

		transport.AcknowledgeInterrupt(3);
		Assert.Throws<ArgumentOutOfRangeException>(() => transport.AcknowledgeInterrupt(4));
	}

	[Fact]
	public void ResetClearsStatusAndQueueSelectorCache()
	{
		var registers = new FakeVirtIOMmioRegisters();
		var transport = Create(registers);
		transport.TryGetQueue(0, out _, out _);
		registers.Writes.Clear();

		transport.Reset();
		transport.TryGetQueue(0, out _, out _);

		Assert.Equal(0u, registers.GetWrittenValue(VirtIOMmioRegisters.Status));
		Assert.Contains(VirtIOMmioRegisters.QueueSelect, registers.Writes);
	}

	[Fact]
	public void DisposedTransportRejectsAllRegisterOperations()
	{
		var registers = new FakeVirtIOMmioRegisters();
		var transport = Create(registers);
		Assert.True(transport.TryDispose(out var error), error);
		registers.Writes.Clear();
		var generationReads = registers.GenerationReadCount;

		Assert.Throws<ObjectDisposedException>(() => transport.ReadStatus());
		Assert.Throws<ObjectDisposedException>(() => transport.WriteStatus(0));
		Assert.Throws<ObjectDisposedException>(() => transport.ReadDeviceFeatures(0));
		Assert.Throws<ObjectDisposedException>(() => transport.WriteDriverFeatures(0, 0));
		Assert.Throws<ObjectDisposedException>(() => transport.TryGetQueue(0, out _, out _));
		Assert.Throws<ObjectDisposedException>(() => transport.ConfigureQueue(0, 8, new VirtIOQueueAddresses(0x1000, 0x2000, 0x3000)));
		Assert.Throws<ObjectDisposedException>(() => transport.SetQueueReady(0, true));
		Assert.Throws<ObjectDisposedException>(() => transport.Notify(0, 0));
		Assert.Throws<ObjectDisposedException>(() => transport.ReadConfigGeneration());
		Assert.Throws<ObjectDisposedException>(() => transport.ReadConfig8(0));
		Assert.Throws<ObjectDisposedException>(() => transport.ReadConfig16(0));
		Assert.Throws<ObjectDisposedException>(() => transport.ReadConfig32(0));
		Assert.Throws<ObjectDisposedException>(() => transport.ReadConfig64(0));
		Assert.Throws<ObjectDisposedException>(() => transport.WriteConfig8(0, 0));
		Assert.Throws<ObjectDisposedException>(() => transport.WriteConfig16(0, 0));
		Assert.Throws<ObjectDisposedException>(() => transport.WriteConfig32(0, 0));
		Assert.Throws<ObjectDisposedException>(() => transport.ReadInterruptStatus());
		Assert.Throws<ObjectDisposedException>(() => transport.AcknowledgeInterrupt(1));
		Assert.Throws<ObjectDisposedException>(() => transport.Reset());
		Assert.Empty(registers.Writes);
		Assert.Equal(generationReads, registers.GenerationReadCount);
	}

	private static VirtIOMmioTransport Create(FakeVirtIOMmioRegisters registers)
	{
		Assert.True(VirtIOMmioTransport.TryCreate(registers, out var transport, out var error), error);
		return transport;
	}
}
