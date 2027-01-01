// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mosa.DeviceDriver.VirtIO.PCI;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class VirtIOPciAlternateAccessTests
{
	private const uint AlternateOffset = 0x80;
	private const uint DataOffset = AlternateOffset + 16;

	[Fact]
	public void ParserSeparatesAlternateWindowsFromDirectStructures()
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0x60, 16, 1, 0, 0, 0x100, 0x40);
		configuration.AddCapability(0x60, 0x80, 20, 5, 0, 0, 0x12345678, 4);
		configuration.AddCapability(0x80, 0xA0, 24, 5, 0, 0, 0, 0);
		configuration.AddCapability(0xA0, 0, 16, 3, 0, 0, 0x300, 1);

		var parsed = VirtIOPciCapabilities.ParseSet(configuration, CreateBars(0x1000), 0x10);

		Assert.Equal(2, parsed.Structures.Count);
		Assert.DoesNotContain(parsed.Structures, capability => capability.Type == VirtIOPciCapabilityType.PciConfiguration);
		Assert.Equal(2, parsed.AlternateAccess.Count);
		Assert.All(parsed.AlternateAccess, capability => Assert.True(capability.IsUsable));
		Assert.Equal(0x60u, parsed.AlternateAccess[0].CapabilityOffset);
		Assert.Equal(0x70u, parsed.AlternateAccess[0].DataOffset);
		Assert.Equal(parsed.Structures.Count, VirtIOPciCapabilities.Parse(configuration, CreateBars(0x1000), 0x10).Count);
	}

	[Theory]
	[InlineData(16)]
	[InlineData(19)]
	public void ParserRetainsShortAlternateCapabilityWithoutReadingSelectors(byte length)
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		configuration.AddCapability(0x40, 0, length, 5, 0, 0, 0, 0);

		var parsed = VirtIOPciCapabilities.ParseSet(configuration, CreateBars(0x1000), 0x10);

		var alternate = Assert.Single(parsed.AlternateAccess);
		Assert.False(alternate.IsUsable);
		Assert.NotNull(alternate.ValidationError);
		Assert.DoesNotContain(configuration.Operations, operation => operation == "r32:0x48" || operation == "r32:72");
	}

	[Fact]
	public void WindowProgramsEverySelectorAndUsesNaturalWidth()
	{
		var fixture = CreateFixture(targetOffset: 0x100, targetLength: 0x40);
		fixture.Bar.Set32(0x104, 0xAABBCCDD);
		fixture.Configuration.Operations.Clear();

		Assert.Equal(0xAABBCCDDu, fixture.Window.Read32(4));
		fixture.Window.Write16(2, 0x1234);

		var operations = fixture.Configuration.Operations.Where(operation => !operation.StartsWith("window-", StringComparison.Ordinal)).ToArray();
		Assert.Equal(new[]
		{
			$"w8:{AlternateOffset + 4}:0",
			$"w32:{AlternateOffset + 12}:00000004",
			$"w32:{AlternateOffset + 8}:00000104",
			$"r8:{AlternateOffset + 4}",
			$"r32:{AlternateOffset + 12}",
			$"r32:{AlternateOffset + 8}",
			$"r32:{DataOffset}",
			$"w8:{AlternateOffset + 4}:0",
			$"w32:{AlternateOffset + 12}:00000002",
			$"w32:{AlternateOffset + 8}:00000102",
			$"r8:{AlternateOffset + 4}",
			$"r32:{AlternateOffset + 12}",
			$"r32:{AlternateOffset + 8}",
			$"w16:{DataOffset}:4660"
		}, operations);
		Assert.Equal(0x1234, fixture.Bar.Read16(0x102));
		Assert.Equal(2u, fixture.Configuration.Get32(AlternateOffset + 12));
		Assert.Equal(0x102u, fixture.Configuration.Get32(AlternateOffset + 8));
	}

	[Fact]
	public void RejectedAccessNeverTouchesDataWindow()
	{
		var fixture = CreateFixture(targetOffset: 1, targetLength: 4, barSize: 8);
		fixture.Configuration.Operations.Clear();

		Assert.Throws<ArgumentException>(() => fixture.Window.Read32(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Window.Read32(4));
		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Window.Read8(4));
		Assert.Throws<ArgumentException>(() => fixture.Window.Read16(1));

		Assert.DoesNotContain(fixture.Configuration.Operations, operation => operation.StartsWith($"r8:{DataOffset}", StringComparison.Ordinal) || operation.StartsWith($"r16:{DataOffset}", StringComparison.Ordinal) || operation.StartsWith($"r32:{DataOffset}", StringComparison.Ordinal) || operation.StartsWith($"w8:{DataOffset}", StringComparison.Ordinal) || operation.StartsWith($"w16:{DataOffset}", StringComparison.Ordinal) || operation.StartsWith($"w32:{DataOffset}", StringComparison.Ordinal));
		Assert.DoesNotContain(fixture.Configuration.Operations, operation => operation.StartsWith("w8:", StringComparison.Ordinal) || operation.StartsWith("w16:", StringComparison.Ordinal) || operation.StartsWith("w32:", StringComparison.Ordinal));
	}

	[Fact]
	public void RejectsTargetBeyondBarBeforeProgramming()
	{
		var fixture = CreateFixture(targetOffset: 0xFFC, targetLength: 8, barSize: 0x1000);
		fixture.Configuration.Operations.Clear();

		Assert.Throws<ArgumentOutOfRangeException>(() => fixture.Window.Read32(4));
		Assert.DoesNotContain(fixture.Configuration.Operations, operation => operation.StartsWith("w", StringComparison.Ordinal) || operation == $"r32:{DataOffset}");
	}

	[Fact]
	public void Rejects32BitSelectorOverflowBeforeProgramming()
	{
		var configuration = new FakeVirtIOPciAlternateConfigurationSpace(DataOffset);
		configuration.AddAlternate(AlternateOffset, 0, 20);
		configuration.AddBar(0, new FakeVirtIOPciRegisterRegion(8));
		var bars = CreateBars(0x100000010);
		var window = new VirtIOPciConfigurationWindow(configuration, new VirtIOPciAlternateCapability(AlternateOffset), CreateTarget(0xFFFFFFFC, 8), bars);
		configuration.Operations.Clear();

		Assert.Throws<ArgumentOutOfRangeException>(() => window.Read32(4));
		Assert.DoesNotContain(configuration.Operations, operation => operation.StartsWith("w", StringComparison.Ordinal) || operation == $"r32:{DataOffset}");
	}

	[Fact]
	public void SelectorFailureOrReadFailureDoesNotTouchDataWindow()
	{
		var fixture = CreateFixture(targetOffset: 0, targetLength: 0x40);
		fixture.Configuration.RejectedSelectorOffset = AlternateOffset + 12;
		fixture.Configuration.Operations.Clear();

		Assert.Throws<InvalidOperationException>(() => fixture.Window.Read32(0));
		Assert.DoesNotContain(fixture.Configuration.Operations, operation => operation == $"r32:{DataOffset}");

		fixture = CreateFixture(targetOffset: 0, targetLength: 0x40);
		fixture.Configuration.ThrowOnReadOffset = DataOffset;
		fixture.Configuration.Operations.Clear();
		Assert.Throws<InvalidOperationException>(() => fixture.Window.Read32(0));
		Assert.DoesNotContain(fixture.Configuration.Operations, operation => operation.StartsWith("window-r", StringComparison.Ordinal));

		fixture = CreateFixture(targetOffset: 0, targetLength: 0x40);
		fixture.Configuration.ThrowOnWriteOffset = AlternateOffset + 8;
		fixture.Configuration.ThrowOnWriteValue = 0;
		fixture.Configuration.Operations.Clear();
		Assert.Throws<InvalidOperationException>(() => fixture.Window.Read8(0));
		Assert.DoesNotContain(fixture.Configuration.Operations, operation => operation == $"r8:{DataOffset}");
	}

	[Fact]
	public void IsrSideEffectOccursOnDataReadNotSelectorProgramming()
	{
		var fixture = CreateFixture(targetOffset: 0x200, targetLength: 1);
		fixture.Bar.Set8(0x200, 3);
		fixture.Bar.IsrOffset = 0x200;
		fixture.Configuration.Operations.Clear();

		Assert.Equal(3, fixture.Window.Read8(0));
		Assert.Equal(1, fixture.Bar.IsrReads);
		Assert.Equal(0, fixture.Bar.Read8(0x200));
		Assert.Equal(2, fixture.Bar.IsrReads);
		Assert.Equal(0, fixture.Window.Read8(0));
		Assert.Equal(3, fixture.Bar.IsrReads);
	}

	[Fact]
	public async Task SharedWindowSerializesSelectorAndDataTransactions()
	{
		var fixture = CreateFixture(targetOffset: 0, targetLength: 0x40);
		var second = new VirtIOPciConfigurationWindow(fixture.Configuration, new VirtIOPciAlternateCapability(AlternateOffset), CreateTarget(0x100, 0x40), new[] { fixture.BarMetadata, null, null, null, null, null });
		fixture.Bar.Set32(0, 0x11111111);
		fixture.Bar.Set32(0x100, 0x22222222);
		var failures = new List<Exception>();
		var workers = new List<Task>();
		for (var index = 0; index < 8; index++)
		{
			var firstWorker = index % 2 == 0;
			workers.Add(Task.Run(() =>
			{
				try
				{
					for (var iteration = 0; iteration < 100; iteration++)
					{
						var expected = firstWorker ? 0x11111111u : 0x22222222u;
						var actual = firstWorker ? fixture.Window.Read32(0) : second.Read32(0);
						if (actual != expected)
							throw new InvalidOperationException($"Torn window: expected {expected:X8}, got {actual:X8}");
					}
				}
				catch (Exception exception)
				{
					lock (failures)
						failures.Add(exception);
				}
			}));
		}
		await Task.WhenAll(workers);

		Assert.Empty(failures);
	}

	[Fact]
	public void InvalidationRejectsAccessWithoutTouchingConfigurationSpace()
	{
		var fixture = CreateFixture(targetOffset: 0, targetLength: 0x40);
		fixture.Window.Invalidate();
		fixture.Configuration.Operations.Clear();

		Assert.Throws<ObjectDisposedException>(() => fixture.Window.Read8(0));
		Assert.Throws<ObjectDisposedException>(() => fixture.Window.Write8(0, 1));
		Assert.Empty(fixture.Configuration.Operations);
	}

	[Fact]
	public void SessionDisposeInvalidatesEveryRegion()
	{
		var fixture = CreateFixture(targetOffset: 0, targetLength: 0x40);
		var bars = new[] { fixture.BarMetadata, null, null, null, null, null };
		var session = new VirtIOPciAlternateMappingSession(fixture.Configuration, bars, fixture.Alternate, fixture.Target, fixture.Target, fixture.Target, fixture.Target);
		session.Dispose();
		fixture.Configuration.Operations.Clear();

		Assert.Throws<ObjectDisposedException>(() => session.Common.Read8(0));
		Assert.Throws<ObjectDisposedException>(() => session.Notify.Read8(0));
		Assert.Throws<ObjectDisposedException>(() => session.ISR.Read8(0));
		Assert.Throws<ObjectDisposedException>(() => session.Device.Read8(0));
		Assert.Empty(fixture.Configuration.Operations);
	}

	private static Fixture CreateFixture(ulong targetOffset, ulong targetLength, ulong barSize = 0x1000)
	{
		var configuration = new FakeVirtIOPciAlternateConfigurationSpace(DataOffset);
		configuration.AddAlternate(AlternateOffset, 0, 20);
		var bar = new FakeVirtIOPciRegisterRegion(barSize);
		configuration.AddBar(0, bar);
		var bars = CreateBars(barSize);
		var alternate = new VirtIOPciAlternateCapability(AlternateOffset);
		var target = CreateTarget(targetOffset, targetLength);
		return new Fixture(configuration, bar, bars[0], alternate, target, new VirtIOPciConfigurationWindow(configuration, alternate, target, bars));
	}

	private static VirtIOPciCapability CreateTarget(ulong offset, ulong length)
	{
		var configuration = new FakeVirtIOPciConfigurationSpace();
		configuration.Set8(0x34, 0x40);
		if (offset <= uint.MaxValue && length <= uint.MaxValue)
			configuration.AddCapability(0x40, 0, 16, 1, 0, 0, (uint)offset, (uint)length);
		else
		{
			configuration.Set8(0x40, 9);
			configuration.Set8(0x41, 0);
			configuration.Set8(0x42, 16);
			configuration.Set8(0x43, 1);
			configuration.Set8(0x44, 0);
			configuration.Set32(0x48, (uint)offset);
			configuration.Set32(0x4C, (uint)length);
		}
		var bars = CreateBars(0x10000000000);
		return VirtIOPciCapabilities.Parse(configuration, bars, 0x10)[0];
	}

	private static VirtIOPciBar[] CreateBars(ulong size)
	{
		var bars = new VirtIOPciBar[6];
		bars[0] = new VirtIOPciBar(VirtIOPciBarKind.Memory64, 0x100000000, size);
		return bars;
	}

	private sealed class Fixture
	{
		public Fixture(FakeVirtIOPciAlternateConfigurationSpace configuration, FakeVirtIOPciRegisterRegion bar, VirtIOPciBar barMetadata, VirtIOPciAlternateCapability alternate, VirtIOPciCapability target, VirtIOPciConfigurationWindow window)
		{
			Configuration = configuration;
			Bar = bar;
			BarMetadata = barMetadata;
			Alternate = alternate;
			Target = target;
			Window = window;
		}

		public FakeVirtIOPciAlternateConfigurationSpace Configuration { get; }
		public FakeVirtIOPciRegisterRegion Bar { get; }
		public VirtIOPciBar BarMetadata { get; }
		public VirtIOPciAlternateCapability Alternate { get; }
		public VirtIOPciCapability Target { get; }
		public VirtIOPciConfigurationWindow Window { get; }
	}
}
