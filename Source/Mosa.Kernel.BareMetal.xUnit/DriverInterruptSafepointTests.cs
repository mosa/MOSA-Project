// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class DriverInterruptSafepointTests
{
	[Theory]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.Framework.BaseDeviceDriver")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.Disks.DiskDeviceDriver")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.Disks.PartitionDeviceDriver")]
	[InlineData("Mosa.FileSystem", "Mosa.FileSystem.FAT.FatFileSystemDevice")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.IDEController")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.PCIController")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardKeyboard")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardMouse")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.Intel.IntelEthernetController82540EM")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.VirtIO.Devices.VirtIONet")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.VMware.VMwareSVGA2")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.VMware.VMwareVMXNET3")]
	public void InterruptCallbackExcludesCompilerSafepoints(string assemblyName, string typeName)
	{
		var assembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, assemblyName + ".dll"));
		var type = assembly.GetType(typeName, throwOnError: true);
		var method = type.GetMethod("OnInterrupt", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);
		Assert.NotNull(method);
		Assert.True(method.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == "Mosa.Runtime.NoSafePointAttribute") ||
			type.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == "Mosa.Runtime.NoSafePointAttribute"),
			$"{typeName}.OnInterrupt must exclude compiler-inserted safepoints.");
	}

	[Theory]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.HardwareAbstraction.InterruptSpinLock", "Enter")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.HardwareAbstraction.InterruptSpinLock", "Exit")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.HardwareAbstraction.IOPortReadWrite", "Write8")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.HardwareAbstraction.HAL", "Out8")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.Misc.ConstrainedPointer", "CheckOffset")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardMouse", "InitializeController")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardMouse", "CaptureInterrupt")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardMouse", "WriteRegister")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardMouse", "ReadRegister")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardMouse", "WaitReady")]
	public void IrqLockedHelpersExcludeCompilerSafepoints(string assemblyName, string typeName, string methodName)
	{
		var assembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, assemblyName + ".dll"));
		var type = assembly.GetType(typeName, throwOnError: true);
		var methods = type.GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			.Where(method => method.Name == methodName).ToArray();
		Assert.NotEmpty(methods);
		Assert.All(methods, method => Assert.True(method.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == "Mosa.Runtime.NoSafePointAttribute"),
			$"{typeName}.{methodName} must exclude compiler-inserted safepoints."));
	}
}
