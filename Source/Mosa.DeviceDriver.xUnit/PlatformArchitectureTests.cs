// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Services;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

[Collection(HalTestCollection.Name)]
public sealed class PlatformArchitectureTests
{
	[Fact]
	public void ArchitectureFlagsAreIndependent()
	{
		Assert.Equal(1, (int)PlatformArchitecture.X86);
		Assert.Equal(2, (int)PlatformArchitecture.X64);
		Assert.Equal(4, (int)PlatformArchitecture.ARM32);
		Assert.Equal(8, (int)PlatformArchitecture.ARM64);
		Assert.Equal(16, (int)PlatformArchitecture.RISCV64);
		Assert.Equal(PlatformArchitecture.X86AndX64 | PlatformArchitecture.ARM | PlatformArchitecture.RISCV64, PlatformArchitecture.All);
		Assert.Equal(0, (int)(PlatformArchitecture.X86 & PlatformArchitecture.ARM64));
		Assert.Equal(0, (int)(PlatformArchitecture.X64 & PlatformArchitecture.ARM32));
		Assert.Equal(0, (int)(PlatformArchitecture.ARM32 & PlatformArchitecture.ARM64));
	}

	[Theory]
	[InlineData(PlatformArchitecture.X86)]
	[InlineData(PlatformArchitecture.X64)]
	[InlineData(PlatformArchitecture.ARM32)]
	[InlineData(PlatformArchitecture.ARM64)]
	[InlineData(PlatformArchitecture.RISCV64)]
	public void AllTargetsSelectAllArchitectureDriver(PlatformArchitecture architecture)
	{
		HAL.Set(new FakeHardwareAbstraction { Architecture = architecture });
		var service = new DeviceService();
		var entry = new Mosa.DeviceSystem.Framework.Generic.GenericDeviceDriverRegistryEntry
		{
			Platform = PlatformArchitecture.All,
			AutoStart = false,
			HasIRQ = false,
			Factory = () => new OnlineDriver()
		};

		service.RegisterDeviceDriver(new System.Collections.Generic.List<Mosa.DeviceSystem.Framework.DeviceDriverRegistryEntry> { entry });

		Assert.Same(entry, Assert.Single(service.GetDeviceDrivers(Mosa.DeviceSystem.Framework.DeviceBusType.None)));
	}

	private sealed class OnlineDriver : Mosa.DeviceSystem.Framework.BaseDeviceDriver
	{
		public override void Initialize() { }
	}
}
