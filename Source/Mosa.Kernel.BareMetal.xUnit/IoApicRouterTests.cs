// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.ACPI;
using Mosa.Kernel.BareMetal.Intel;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class IoApicRouterTests
{
	private sealed class Registers : IIoApicRegisters
	{
		public readonly uint[] Values = new uint[256];
		public int IgnoreRegister = -1;

		public Registers(uint count) => Values[1] = (count - 1) << 16 | 0x11;

		public uint Read(byte register) => Values[register];

		public void Write(byte register, uint value)
		{
			if (register != IgnoreRegister)
				Values[register] = value;
		}
	}

	[Fact]
	public void ProgramsAllGsisMaskedToBootstrapWithOverrides()
	{
		var first = new Registers(4);
		var second = new Registers(2);
		var controllers = new[] { new IoApicController(first, 0), new IoApicController(second, 4) };
		var overrides = new[] { new MADTInterruptOverride(0, 2, false, false), new MADTInterruptOverride(1, 1, true, false) };

		Assert.Equal(IoApicRoutingError.None, IoApicRouter.TryCreate(controllers, overrides, 3, out var router));
		for (var index = 0u; index < 6; index++)
		{
			var registers = index < 4 ? first : second;
			var pin = index < 4 ? index : index - 4;
			var low = registers.Values[0x10 + pin * 2];
			Assert.True(router.Map.TryGetVector(index, out var vector));
			Assert.Equal((uint)vector, low & 0xFF);
			Assert.Equal(0x10000u, low & 0x10000u);
			Assert.Equal(0x03000000u, registers.Values[0x11 + pin * 2]);
			var expectedFlags = index == 2 ? 0u : index == 1 ? 0x2000u : 0xA000u;
			Assert.Equal(expectedFlags, low & 0xA000u);
		}

		Assert.True(router.TrySetMasked(5, false));
		Assert.False(router.TryRetargetMasked(5, 1));
		Assert.True(router.TrySetMasked(5, true));
		Assert.True(router.TryRetargetMasked(5, 1));
		Assert.Equal(0x01000000u, second.Values[0x13]);
		Assert.True(router.TrySetMasked(5, false));
		Assert.False(router.TrySetMasked(6, false));
		Assert.False(router.TryRetargetMasked(6, 1));
		Assert.False(router.TryRetargetMasked(5, 255));
	}

	[Fact]
	public void DeviceElectricalConfigurationHonorsOverridesAndSharedLines()
	{
		var registers = new Registers(4);
		var controller = new IoApicController(registers, 0);
		var overrides = new[] { new MADTInterruptOverride(1, 1, true, true) };
		Assert.Equal(IoApicRoutingError.None, IoApicRouter.TryCreate([controller], overrides, 0, out var router));
		var timer = router.Map.GetRouteIndex(0);
		var overridden = router.Map.GetRouteIndex(1);
		var ordinary = router.Map.GetRouteIndex(3);

		Assert.False(router.TryConfigureDevice(timer, false, false, true));
		Assert.True(router.TryConfigureDevice(overridden, false, false, true));
		Assert.Equal(0xA000u, registers.Values[0x12] & 0xA000u);
		Assert.True(router.TryConfigureDevice(ordinary, false, false, true));
		Assert.Equal(0u, registers.Values[0x16] & 0xA000u);
		Assert.True(router.TryConfigureDevice(ordinary, false, false, false));
		Assert.False(router.TryConfigureDevice(ordinary, true, true, false));
		Assert.True(router.TrySetMasked(3, false));
		Assert.False(router.TryConfigureDevice(ordinary, true, true, true));
		Assert.True(router.TrySetMasked(3, true));
		Assert.True(router.TryConfigureDevice(ordinary, true, true, true));
		Assert.Equal(0xA000u, registers.Values[0x16] & 0xA000u);
	}

	[Fact]
	public void RefusesInvalidDestinationAndMasksAllControllersOnProgrammingFailure()
	{
		var first = new Registers(2);
		var second = new Registers(2) { IgnoreRegister = 0x11 };
		var controllers = new[] { new IoApicController(first, 0), new IoApicController(second, 2) };
		Assert.Equal(IoApicRoutingError.InvalidDestination, IoApicRouter.TryCreate(controllers, [], 255, out _));

		Assert.Equal(IoApicRoutingError.ProgrammingFailed, IoApicRouter.TryCreate(controllers, [], 1, out var router));
		Assert.Null(router);
		Assert.Equal(0x10000u, first.Values[0x10] & 0x10000u);
		Assert.Equal(0x10000u, first.Values[0x12] & 0x10000u);
		Assert.Equal(0x10000u, second.Values[0x10] & 0x10000u);
		Assert.Equal(0x10000u, second.Values[0x12] & 0x10000u);
		Assert.False(controllers[0].TrySetMasked(0, false));
	}
}
