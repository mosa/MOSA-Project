// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceDriver.VirtIO.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOPciTransportSafetyTests
{
	[Fact]
	public void EnableRequiresCompleteConfiguration()
	{
		var transport = TransportFactory.CreateTransport(out _, out _);

		Assert.Throws<InvalidOperationException>(() => transport.SetQueueReady(0, true));
	}

	[Fact]
	public void QueueAddressOverflowIsRejectedBeforeRegisterWrites()
	{
		var transport = TransportFactory.CreateTransport(out var common, out _);
		common.Operations.Clear();
		var addresses = new VirtIOQueueAddresses(ulong.MaxValue - 15, 0x2000, 0x3000);

		Assert.Throws<ArgumentOutOfRangeException>(() => transport.ConfigureQueue(0, 8, addresses));

		Assert.Empty(common.Operations);
	}

	[Fact]
	public void FailedAddressWriteQuarantinesQueueUntilConfirmedReset()
	{
		var transport = TransportFactory.CreateTransport(out var common, out _);
		common.ThrowOnWriteOffset = VirtIOPciCommonRegisters.QueueDriverHigh;
		var addresses = new VirtIOQueueAddresses(0x1000, 0x2000, 0x3000);

		Assert.Throws<InvalidOperationException>(() => transport.ConfigureQueue(0, 8, addresses));
		Assert.Throws<InvalidOperationException>(() => transport.SetQueueReady(0, true));
		Assert.False(transport.TryGetQueue(0, out _, out _));

		transport.Reset();
		Assert.Throws<InvalidOperationException>(() => transport.SetQueueReady(0, true));
		Assert.Equal(0u, transport.ReadStatus());
		Assert.True(transport.TryGetQueue(0, out _, out _));
		transport.ConfigureQueue(0, 8, addresses);
		transport.SetQueueReady(0, true);
	}

	[Fact]
	public void ZeroStatusWithoutResetRequestDoesNotClearQuarantine()
	{
		var transport = TransportFactory.CreateTransport(out var common, out _);
		common.ThrowOnWriteOffset = VirtIOPciCommonRegisters.QueueDriverHigh;
		var addresses = new VirtIOQueueAddresses(0x1000, 0x2000, 0x3000);
		Assert.Throws<InvalidOperationException>(() => transport.ConfigureQueue(0, 8, addresses));

		Assert.Equal(0u, transport.ReadStatus());
		Assert.False(transport.TryGetQueue(0, out _, out _));
		Assert.Throws<InvalidOperationException>(() => transport.ConfigureQueue(0, 8, addresses));
	}

	[Fact]
	public void FailedResetWriteDoesNotConfirmReset()
	{
		var transport = TransportFactory.CreateTransport(out var common, out _);
		common.ThrowOnStatusWrite = true;

		Assert.Throws<InvalidOperationException>(() => transport.Reset());
		common.ThrowOnStatusWrite = false;
		Assert.Equal(0u, transport.ReadStatus());
		Assert.Throws<InvalidOperationException>(() => transport.TryGetQueue(0, out _, out _));

		transport.Reset();
		Assert.Equal(0u, transport.ReadStatus());
		Assert.True(transport.TryGetQueue(0, out _, out _));
	}

	[Fact]
	public void PublicResetCannotReopenFailedDisposal()
	{
		var transport = TransportFactory.CreateTransport(out var common, out var mapper);
		common.ThrowOnStatusWrite = true;

		Assert.False(transport.TryDispose(out var error));
		Assert.NotNull(error);
		Assert.Throws<ObjectDisposedException>(() => transport.Reset());
		Assert.Throws<ObjectDisposedException>(() => transport.ReadDeviceFeatures(0));
		Assert.Equal(0, mapper.Session.DisposeAttempts);
	}

	[Fact]
	public void ConstructorReadFailureReleasesOwnedSession()
	{
		var configuration = TransportFactory.CreateConfiguration();
		var common = new FakeVirtIOPciCommonRegion(0x100) { ThrowOnNumQueuesRead = true };
		var mapper = new FakeVirtIOPciRegionMapper();
		mapper.Add(VirtIOPciCapabilityType.Common, common);
		mapper.Add(VirtIOPciCapabilityType.Notify, new FakeVirtIOPciRegisterRegion(0x100));
		mapper.Add(VirtIOPciCapabilityType.ISR, new FakeVirtIOPciRegisterRegion(1));

		Assert.False(VirtIOPciTransport.TryCreate(configuration, TransportFactory.CreateBars(), mapper, new FakeVirtIOPciWait(), 16, out var transport, out var error));

		Assert.Null(transport);
		Assert.NotNull(error);
		Assert.Equal(1, mapper.Session.DisposeAttempts);
		Assert.True(mapper.Session.Disposed);
	}

	[Fact]
	public void RegionGetterFailureReleasesOwnedSession()
	{
		var configuration = TransportFactory.CreateConfiguration();
		var mapper = new ThrowingGetterMapper();

		Assert.False(VirtIOPciTransport.TryCreate(configuration, TransportFactory.CreateBars(), mapper, new FakeVirtIOPciWait(), 16, out var transport, out var error));

		Assert.Null(transport);
		Assert.NotNull(error);
		Assert.Equal(1, mapper.Session.DisposeAttempts);
		Assert.True(mapper.Session.Disposed);
	}

	[Fact]
	public void FreshDisposalResetsBeforeReleasingMappings()
	{
		var transport = TransportFactory.CreateTransport(out var common, out var mapper);
		transport.WriteStatus(VirtIOStatus.Acknowledge | VirtIOStatus.Driver | VirtIOStatus.DriverOk);
		common.Operations.Clear();

		Assert.True(transport.TryDispose(out var error));

		Assert.Null(error);
		Assert.Contains("w8:20:0", common.Operations);
		Assert.True(mapper.Session.Disposed);
	}

	[Fact]
	public void QueueSelectionFailureQuarantinesQueue()
	{
		var transport = TransportFactory.CreateTransport(out var common, out _);
		common.SetQueue(1, 8, 1);
		common.RejectQueueSelection = true;

		Assert.Throws<InvalidOperationException>(() => transport.TryGetQueue(1, out _, out _));
		Assert.False(transport.TryGetQueue(1, out _, out _));
	}

	[Fact]
	public void MappingValidationFailureReleasesOwnedSession()
	{
		var configuration = TransportFactory.CreateConfiguration();
		var mapper = new FakeVirtIOPciRegionMapper();
		mapper.Add(VirtIOPciCapabilityType.Common, new FakeVirtIOPciCommonRegion(8));
		mapper.Add(VirtIOPciCapabilityType.Notify, new FakeVirtIOPciRegisterRegion(0x100));
		mapper.Add(VirtIOPciCapabilityType.ISR, new FakeVirtIOPciRegisterRegion(1));

		Assert.False(VirtIOPciTransport.TryCreate(configuration, TransportFactory.CreateBars(), mapper, new FakeVirtIOPciWait(), 16, out var transport, out var error));

		Assert.Null(transport);
		Assert.NotNull(error);
		Assert.Equal(1, mapper.Session.DisposeAttempts);
		Assert.True(mapper.Session.Disposed);
	}

	[Fact]
	public void DisposalRequiresConfirmedResetAndRetriesRelease()
	{
		var transport = TransportFactory.CreateTransport(out var common, out var mapper, out var wait);
		common.DelayResetCompletion = true;
		wait.Result = false;

		Assert.False(transport.TryDispose(out var error));
		Assert.NotNull(error);
		Assert.Equal(0, mapper.Session.DisposeAttempts);
		Assert.Throws<ObjectDisposedException>(() => transport.ReadDeviceFeatures(0));
		Assert.Throws<ObjectDisposedException>(() => transport.ReadStatus());

		common.DelayResetCompletion = false;
		wait.Result = true;
		mapper.Session.ThrowOnceOnDispose = true;
		Assert.False(transport.TryDispose(out error));
		Assert.Equal(1, mapper.Session.DisposeAttempts);
		Assert.Throws<ObjectDisposedException>(() => transport.Reset());
		Assert.Throws<ObjectDisposedException>(() => transport.ReadStatus());
		Assert.True(transport.TryDispose(out error));
		Assert.Null(error);
		Assert.Equal(2, mapper.Session.DisposeAttempts);
		Assert.True(mapper.Session.Disposed);
		Assert.Throws<ObjectDisposedException>(() => transport.ReadStatus());
	}

	private sealed class ThrowingGetterMapper : IVirtIOPciRegionMapper
	{
		public FakeVirtIOPciMappingSession Session { get; private set; }

		public IVirtIOPciMappingSession Map(System.Collections.Generic.IReadOnlyList<VirtIOPciBar> bars, VirtIOPciCapability common, VirtIOPciCapability notify, VirtIOPciCapability isr, VirtIOPciCapability device)
		{
			Session = new FakeVirtIOPciMappingSession(new FakeVirtIOPciCommonRegion(0x100), new FakeVirtIOPciRegisterRegion(0x100), new FakeVirtIOPciRegisterRegion(1), null)
			{
				ThrowOnCommonGetter = true
			};
			return Session;
		}
	}

	private static class TransportFactory
	{
		public static VirtIOPciTransport CreateTransport(out FakeVirtIOPciCommonRegion common, out FakeVirtIOPciRegionMapper mapper)
		{
			return CreateTransport(out common, out mapper, out _);
		}

		public static VirtIOPciTransport CreateTransport(out FakeVirtIOPciCommonRegion common, out FakeVirtIOPciRegionMapper mapper, out FakeVirtIOPciWait wait)
		{
			var configuration = CreateConfiguration();
			wait = new FakeVirtIOPciWait();
			common = new FakeVirtIOPciCommonRegion(0x100);
			common.SetQueue(0, 8, 0);
			mapper = new FakeVirtIOPciRegionMapper();
			mapper.Add(VirtIOPciCapabilityType.Common, common);
			mapper.Add(VirtIOPciCapabilityType.Notify, new FakeVirtIOPciRegisterRegion(0x100));
			mapper.Add(VirtIOPciCapabilityType.ISR, new FakeVirtIOPciRegisterRegion(1));
			mapper.Add(VirtIOPciCapabilityType.Device, new FakeVirtIOPciRegisterRegion(0x20));
			Assert.True(VirtIOPciTransport.TryCreate(configuration, CreateBars(), mapper, wait, 16, out var transport, out var error), error);
			transport.Reset();
			Assert.Equal(0u, transport.ReadStatus());
			return transport;
		}

		public static FakeVirtIOPciConfigurationSpace CreateConfiguration()
		{
			var configuration = new FakeVirtIOPciConfigurationSpace();
			configuration.Set16(0x00, 0x1AF4);
			configuration.Set16(0x02, 0x1042);
			configuration.Set16(0x06, 0x10);
			configuration.Set8(0x34, 0x40);
			configuration.AddCapability(0x40, 0x60, 16, 1, 0, 0, 0x100, 0x40);
			configuration.AddCapability(0x60, 0x80, 20, 2, 0, 0, 0x200, 0x100, 4);
			configuration.AddCapability(0x80, 0xA0, 16, 3, 0, 0, 0x300, 1);
			configuration.AddCapability(0xA0, 0, 16, 4, 0, 0, 0x400, 0x20);
			return configuration;
		}

		public static VirtIOPciBar[] CreateBars()
		{
			var bars = new VirtIOPciBar[6];
			bars[0] = new VirtIOPciBar(VirtIOPciBarKind.Memory64, 0x100000000, 0x1000);
			return bars;
		}
	}
}
