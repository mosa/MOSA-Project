// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Kernel.BareMetal.Intel;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class IoApicRoutingMapTests
{
	private sealed class Registers(uint count) : IIoApicRegisters
	{
		public uint Read(byte register) => register == 1 ? ((count - 1) << 16) | 0x11 : 0;

		public void Write(byte register, uint value) { }
	}

	private static IoApicController Controller(uint start, uint count) => new(new Registers(count), start);

	[Fact]
	public void AssignsDistinctVectorsAndTranslatesTimerOverrideAcrossControllers()
	{
		var controllers = new[] { Controller(24, 4), Controller(0, 24) };
		var overrides = new[] { new MADTInterruptOverride(0, 2, false, false), new MADTInterruptOverride(9, 25, true, true) };

		Assert.Equal(IoApicRoutingError.None, IoApicRoutingMap.TryCreate(controllers, overrides, out var map));
		Assert.Equal(28, map.Count);
		Assert.True(map.TryGetVector(2, out var timerVector));
		Assert.Equal(32, timerVector);
		Assert.True(map.TryResolveIsa(0, out var timerGsi));
		Assert.Equal(2u, timerGsi);
		Assert.True(map.TryResolveIsa(9, out var overrideGsi));
		Assert.Equal(25u, overrideGsi);
		Assert.True(map.TryResolveIsa(1, out var keyboardGsi));
		Assert.Equal(1u, keyboardGsi);
		Assert.False(map.TryResolveIsa(16, out _));
		Assert.Equal(map.GetRouteIndex(25), map.GetDeviceRouteIndex(9, true));
		Assert.Equal(map.GetRouteIndex(9), map.GetDeviceRouteIndex(9, false));
		Assert.Equal(-1, map.GetDeviceRouteIndex(16, true));
		Assert.Equal(-1, map.GetDeviceRouteIndex(uint.MaxValue, true));
		Assert.Equal(-1, map.GetDeviceRouteIndex(28, false));

		var seen = new HashSet<byte>();
		for (var gsi = 0u; gsi < 28; gsi++)
		{
			Assert.True(map.TryGetVector(gsi, out var vector));
			Assert.InRange(vector, (byte)32, (byte)244);
			Assert.True(seen.Add(vector));
			Assert.True(map.TryGetGlobalInterrupt(vector, out var result));
			Assert.Equal(gsi, result);
		}

		Assert.False(map.TryGetVector(28, out _));
		Assert.False(map.TryGetGlobalInterrupt(31, out _));
		Assert.False(map.TryGetGlobalInterrupt(245, out _));
		Assert.False(map.TryGetGlobalInterrupt(uint.MaxValue, out _));
	}

	[Fact]
	public void RejectsOverlappingRangesUncoveredOverridesAndMissingTimer()
	{
		Assert.Equal(IoApicRoutingError.NoControllers, IoApicRoutingMap.TryCreate([], [], out _));
		Assert.Equal(IoApicRoutingError.InvalidController, IoApicRoutingMap.TryCreate([null], [], out _));
		Assert.Equal(IoApicRoutingError.OverlappingRanges, IoApicRoutingMap.TryCreate([Controller(0, 24), Controller(23, 8)], [], out _));
		Assert.Equal(IoApicRoutingError.MissingTimer, IoApicRoutingMap.TryCreate([Controller(24, 8)], [], out _));
		Assert.Equal(IoApicRoutingError.MissingOverrideTarget, IoApicRoutingMap.TryCreate([Controller(0, 24)], [new MADTInterruptOverride(9, 25, false, false)], out _));
		Assert.Equal(IoApicRoutingError.InvalidOverride, IoApicRoutingMap.TryCreate([Controller(0, 24)], [new MADTInterruptOverride(16, 1, false, false)], out _));
		Assert.Equal(IoApicRoutingError.InvalidOverride, IoApicRoutingMap.TryCreate([Controller(0, 24)], [new MADTInterruptOverride(1, 1, false, false), new MADTInterruptOverride(1, 2, false, false)], out _));
		Assert.Equal(IoApicRoutingError.InvalidOverride, IoApicRoutingMap.TryCreate([Controller(0, 24)], [new MADTInterruptOverride(1, 1, false, false), new MADTInterruptOverride(2, 1, false, false)], out _));
	}

	[Fact]
	public void EnforcesVectorCapacityWithoutCollidingWithReservedVectors()
	{
		Assert.Equal(IoApicRoutingError.None, IoApicRoutingMap.TryCreate([Controller(0, 120), Controller(120, 93)], [], out var map));
		Assert.Equal(213, map.Count);
		Assert.True(map.TryGetVector(212, out var vector));
		Assert.Equal(244, vector);
		Assert.Equal(IoApicRoutingError.TooManyRedirections, IoApicRoutingMap.TryCreate([Controller(0, 120), Controller(120, 94)], [], out _));
	}
}
